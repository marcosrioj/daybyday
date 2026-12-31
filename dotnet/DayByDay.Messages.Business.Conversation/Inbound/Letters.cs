using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Inbound;

// What every step of a message that arrived shares: taking it once, opening it again, looking whether the user may answer the
// conversation, and writing down what became of it. The caller holds the lock of the user and saves.
internal sealed class Letters(
    MessageStore store,
    PlannerItems items,
    MessageThreads threads,
    MessageChannelSet channels,
    Outcomes outcomes,
    TimeProvider clock
)
{
    // Who found out what the words mean, in the place of the assistant that writes a message.
    private const string Reader = "OpenAI";

    // The conversation that the user answers, with its item and the account that lets them. Item is null in a free one. Same
    // says that the item is still what the last message told.
    public sealed record Match(ConversationEntry Thread, PlannerItem? Item, bool Same, Access Access);

    // One worker at a time looks at a message, because finding out what it means can take a while and cost money.
    public async Task<bool> Claim(MessagesDbContext db, Guid id, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await db
                .Receipts.Where(row =>
                    row.Id == id && row.State == ReceiptEntry.Waiting && row.NextAttemptUtc <= now
                )
                .ExecuteUpdateAsync(
                    set => set.SetProperty(row => row.NextAttemptUtc, now + RetryRules.Claim),
                    ct
                ) == 1;
    }

    // Saves the message before anybody looks at what it means, so it is never lost, whatever the next steps come to. Null
    // when a rule of its channel ended it here.
    public async Task<Letter?> Take(MessagesDbContext db, Guid id, CancellationToken ct, ReplayRun? replay)
    {
        var waits = replay?.Receipt
            ?? await db
                .Receipts.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == id && row.State == ReceiptEntry.Waiting, ct);
        if (waits == null)
        {
            return null;
        }
        await channels.Of(waits.Channel).Prepare(db, waits, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (replay != null)
        {
            if (await db.Installations.AnyAsync(row => row.HeldUtc != null, ct))
            {
                return replay.Skip("held");
            }
            if (
                replay.NewReceipt
                && await db.Receipts.AnyAsync(
                    row =>
                        row.MailboxId == waits.MailboxId
                        && row.Provider == waits.Provider
                        && row.ExternalId == waits.ExternalId,
                    ct
                )
            )
            {
                return replay.Skip("in_progress");
            }
        }
        var letter =
            replay == null ? await Open(db, new(id, null), ct) : await Receive(db, waits, replay, ct);
        if (replay != null)
        {
            var message = db.Messages.Local.FirstOrDefault(row => row.ReceiptId == waits.Id);
            if (message != null && replay.NewReceipt)
            {
                if (waits.State == ReceiptEntry.Waiting)
                {
                    waits.NextAttemptUtc = clock.GetUtcNow() + RetryRules.Claim;
                }
                db.Receipts.Add(waits);
                replay.MessageId = message.Id;
            }
            if (letter == null && replay.Intake.Result == null)
            {
                replay.Skip(message?.Reason ?? waits.Outcome ?? "changed");
            }
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return letter;
    }

    // Null when another worker finished it, or when a rule of its channel does.
    public async Task<Letter?> Open(MessagesDbContext db, Arrival arrival, CancellationToken ct)
    {
        var (id, replay) = arrival;
        var state = replay?.Existing == true ? ReceiptEntry.Done : ReceiptEntry.Waiting;
        var receipt = await db.Receipts.SingleOrDefaultAsync(row => row.Id == id && row.State == state, ct);
        if (receipt == null)
        {
            return null;
        }
        var channel = channels.Of(receipt.Channel);
        var message = await db.Messages.SingleOrDefaultAsync(row => row.ReceiptId == id, ct);
        if (message != null)
        {
            var letter = await channel.Open(db, receipt, message, await store.Key(ct), ct);
            if (
                replay != null
                && (
                    await db.Installations.AnyAsync(row => row.HeldUtc != null, ct)
                    || await channel.ReplayProblem(db, replay, ct) != null
                    || letter.Participant?.BlockedUtc != null
                    || (letter.Owner != (message.Leg == MessageEntry.Owner))
                    || message.ParticipantId != null && message.ParticipantId != letter.Participant?.Id
                )
            )
            {
                replay.Reply.End(MessageResults.Skipped, "changed");
                return null;
            }
            return letter with { Replay = replay };
        }
        return replay == null ? await Receive(db, receipt, null, ct) : null;
    }

    private async Task<Letter?> Receive(
        MessagesDbContext db,
        ReceiptEntry receipt,
        ReplayRun? replay,
        CancellationToken ct
    )
    {
        var letter = await channels.Of(receipt.Channel).Take(db, receipt, await store.Key(ct), ct, replay);
        if (letter == null)
        {
            return null;
        }
        if (replay?.Existing == true)
        {
            replay.Intake.Duplicate = "known";
            replay.Intake.End("revalidated");
        }
        else
        {
            replay?.Intake.End(MessageResults.Saved);
            await outcomes.Set(
                db,
                letter.Message,
                MessageStages.Intake,
                MessageResults.Saved,
                OutcomeEntry.Rule,
                null,
                null,
                ct
            );
        }
        return letter with { Replay = replay };
    }

    // Whether what OpenAI understood still counts. The user can change their choices while it reads, and then it does nothing.
    // Operation is what the message would do, or null when it only finds its conversation.
    public async Task<bool> Counts(
        MessagesDbContext db,
        Letter letter,
        ReplyTarget target,
        string? operation,
        CancellationToken ct
    )
    {
        if (!target.Read)
        {
            return true;
        }
        var allows = await channels.Of(letter).Choices(db, letter, ct);
        return allows.Is(MessageOperations.Replies)
            && (!target.Chosen || allows.Is(MessageOperations.Matching))
            && (operation == null || allows.Is(operation));
    }

    // What the user answers, or the reason why their message does nothing. Everything that allows it is read again here,
    // because it can change while the message waits or is read. Operation is what the message would do.
    public async Task<(Match? Match, string? Problem)> Find(
        MessagesDbContext db,
        Letter letter,
        ReplyTarget target,
        string operation,
        CancellationToken ct
    )
    {
        var (access, problem) = await channels.Of(letter).Allowed(db, letter, ct);
        if (problem != null)
        {
            return (null, problem);
        }
        if (!await Counts(db, letter, target, operation, ct))
        {
            return (null, "changed");
        }
        var thread = await db.Conversations.SingleOrDefaultAsync(row => row.Id == target.ThreadId, ct);
        if (thread is not { State: ConversationEntry.Open } || thread.ExpiresUtc <= clock.GetUtcNow())
        {
            return (null, "closed");
        }
        var item = await threads.About(db, thread, ct);
        return item == null && thread.ItemKind != null
            ? (null, "item_removed")
            : (new(thread, item, item == null || items.Facts(item) == thread.Facts, access!), null);
    }

    // Puts the message where it belongs and finishes the receipt, whose own copy of the text ends here. Result says what it
    // did, and is null for one that is not an answer to anything, such as an opt-out. Note is a reason that changes nothing.
    // Read says that OpenAI found out what the words mean, and Asked that it read them and changed nothing by that.
    public async Task Keep(
        MessagesDbContext db,
        Letter letter,
        string kind,
        ConversationEntry? thread,
        Guid? participant,
        string? result,
        PlannerItem? item,
        CancellationToken ct,
        string? review = null,
        bool read = false,
        string? note = null,
        bool asked = false
    )
    {
        var now = clock.GetUtcNow();
        var message = letter.Message;
        if (letter.Replay is { } replay && result != null)
        {
            var acted =
                result is not (MessageResults.Filed or MessageResults.Noted or MessageResults.Unclear);
            replay.Reply.ThreadId ??= thread?.Id;
            if (replay.Reply.Result == null)
            {
                replay.Reply.End(result, review ?? note, item, acted);
            }
            if (replay.Existing)
            {
                if (acted)
                {
                    message.Kind = kind;
                    message.UpdatedUtc = now;
                    message.Version++;
                }
                return;
            }
        }
        message.Kind = kind;
        message.Leg = letter.Owner ? MessageEntry.Owner : MessageEntry.Participant;
        message.ParticipantId = participant;
        message.Reason = review;
        message.NeedsReview = review != null;
        message.Agent = read ? Reader : null;
        message.UpdatedUtc = now;
        // An email stays in the thread that it came in, also when it is about another conversation.
        message.ConversationId ??= thread?.Id;
        if (thread != null)
        {
            thread.UpdatedUtc = now;
            thread.LastUtc = message.CreatedUtc > thread.LastUtc ? message.CreatedUtc : thread.LastUtc;
            thread.Version++;
        }
        Finish(letter.Receipt, review ?? kind, now);
        if (result != null)
        {
            await outcomes.Set(
                db,
                message,
                MessageStages.Reply,
                result,
                read || asked ? OutcomeEntry.Ai : OutcomeEntry.Rule,
                review ?? note,
                item,
                ct
            );
        }
    }

    // Nothing is done and nothing is passed on. The message waits for the user, in its conversation when that is certain and
    // else by itself. A user who wrote it on their own phone expects something, so their phone is told.
    public async Task Review(
        MessagesDbContext db,
        Letter letter,
        string reason,
        ConversationEntry? thread,
        CancellationToken ct,
        bool asked = false
    )
    {
        await Keep(
            db,
            letter,
            MessageEntry.Unmatched,
            thread,
            letter.Owner ? null : letter.Participant?.Id,
            MessageResults.Unclear,
            null,
            ct,
            review: reason,
            asked: asked
        );
        if (letter.Replay?.Existing == true)
        {
            return;
        }
        if (await Home(db, letter, thread, ct) is { } home)
        {
            home.NeedsReview = true;
        }
        if (letter.Owner)
        {
            await channels
                .Of(letter)
                .Answer(
                    db,
                    letter.Key,
                    letter.Receipt.Id,
                    thread,
                    // They may have asked in other words for no more messages.
                    (introduce, _) => WordingRules.Nothing(introduce || ControlRules.Read(letter.Text).Clear),
                    ct
                );
        }
    }

    // The conversation in which a message is, which can be another one than the one that it is about.
    public static async Task<ConversationEntry?> Home(
        MessagesDbContext db,
        Letter letter,
        ConversationEntry? thread,
        CancellationToken ct
    ) =>
        letter.Message.ConversationId is not { } id || id == thread?.Id
            ? thread
            : await db.Conversations.SingleAsync(row => row.Id == id, ct);

    public static void Finish(ReceiptEntry receipt, string outcome, DateTimeOffset now)
    {
        receipt.State = ReceiptEntry.Done;
        receipt.Outcome = outcome;
        receipt.Payload = null;
        receipt.NextAttemptUtc = null;
        receipt.FinishedUtc = now;
    }
}
