using DayByDay.Models.Sms.Constants;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Receive;

// What every kind of reply shares: opening the message that waits, looking again whether the owner may answer the
// conversation, and keeping the message encrypted with the key of the user. The caller holds the lock of the user and saves.
internal sealed class SmsReceipts(
    SmsStore store,
    SmsItems items,
    SmsThreads threads,
    SmsPolicy policy,
    SmsNotices notices,
    IFileVault vault,
    TimeProvider clock
)
{
    // Who found out what the words mean, in the place of the assistant that writes a message.
    private const string Reader = "OpenAI";

    public sealed record Letter(ReceiptEntry Receipt, SmsPayload Payload, UserKey Key);

    // The conversation that the owner answers, with its item, their phone and the number. Item is null in a free one. Same
    // says that the item is still what the last message told.
    public sealed record Match(
        ConversationEntry Thread,
        SmsItem? Item,
        bool Same,
        PhoneEntry Phone,
        SmsStore.Route Route
    );

    // One worker at a time looks at a message, because finding out what it means can take a while and cost money.
    public async Task<bool> Claim(SmsDbContext db, Guid id, CancellationToken ct)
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

    // Null when another worker finished it.
    public async Task<Letter?> Open(SmsDbContext db, Guid id, CancellationToken ct)
    {
        var receipt = await db.Receipts.SingleOrDefaultAsync(
            row => row.Id == id && row.State == ReceiptEntry.Waiting,
            ct
        );
        return receipt == null
            ? null
            : new(receipt, SmsPayload.Open(vault, receipt.Id, receipt.Payload!), await store.Key(ct));
    }

    // The phone and the number of the owner when a text of theirs may do something, or the reason why it may not. Everything
    // that allows it is read again here, because it can change while the text waits or is read.
    public async Task<(PhoneEntry? Phone, SmsStore.Route? Route, string? Problem)> Allowed(
        SmsDbContext db,
        Letter letter,
        CancellationToken ct
    )
    {
        var phone = await store.Phone(db, ct);
        if (phone == null || phone.Digest != letter.Receipt.Sender)
        {
            return (null, null, "phone_changed");
        }
        var route = await store.Current(db, ct);
        if (
            route == null
            || route.Assignment.Id != letter.Receipt.AssignmentId
            || route.Assignment.SuspendedUtc != null
            || route.Line.Status != LineEntry.Active
        )
        {
            return (null, null, "number_changed");
        }
        return (phone, route, await notices.Commands(db, route, phone, ct) ? null : "commands_off");
    }

    // What the owner answers, or the reason why their text does nothing.
    public async Task<(Match? Match, string? Problem)> Find(
        SmsDbContext db,
        Letter letter,
        SmsTarget target,
        CancellationToken ct
    )
    {
        var (phone, route, problem) = await Allowed(db, letter, ct);
        if (problem != null)
        {
            return (null, problem);
        }
        var thread = await db.Conversations.SingleOrDefaultAsync(row => row.Id == target.ThreadId, ct);
        if (thread is not { State: ConversationEntry.Open } || thread.ExpiresUtc <= clock.GetUtcNow())
        {
            return (null, "closed");
        }
        var item = await threads.About(db, thread, ct);
        return item == null && thread.ItemKind != null
            ? (null, "item_removed")
            : (new(thread, item, item == null || items.Facts(item) == thread.Facts, phone!, route!), null);
    }

    // Keeps the message with the key of the user and finishes the receipt, whose own copy of the text ends here.
    public MessageEntry Keep(
        SmsDbContext db,
        Letter letter,
        string kind,
        string leg,
        ConversationEntry? thread,
        Guid? participant,
        string? review = null,
        bool read = false
    )
    {
        var now = clock.GetUtcNow();
        var id = Guid.NewGuid();
        var prices = policy.Prices;
        var message = new MessageEntry
        {
            Id = id,
            UserId = db.UserScope,
            ConversationId = thread?.Id,
            ParticipantId = participant,
            ReceiptId = letter.Receipt.Id,
            Direction = MessageEntry.In,
            Leg = leg,
            Kind = kind,
            Body = letter.Key.SealBody(id, letter.Payload.Text),
            State = SmsStates.Received,
            Reason = review,
            Segments = letter.Receipt.Segments,
            Currency = prices.Currency,
            EstimateMicros = letter.Receipt.Segments * prices.Inbound,
            Source = store.Source,
            Agent = read ? Reader : null,
            NeedsReview = review != null,
            Version = 1,
            CreatedUtc = letter.Receipt.CreatedUtc,
            UpdatedUtc = now,
        };
        db.Messages.Add(message);
        if (thread != null)
        {
            thread.UpdatedUtc = now;
            thread.Version++;
        }
        letter.Receipt.State = ReceiptEntry.Done;
        letter.Receipt.Outcome = review ?? kind;
        letter.Receipt.Payload = null;
        letter.Receipt.NextAttemptUtc = null;
        letter.Receipt.FinishedUtc = now;
        return message;
    }

    // Nothing is done and nothing is passed on. The message waits for the owner, in its conversation when that is certain and
    // else by itself. An owner who wrote it on their own phone expects something, so their phone is told.
    public async Task Review(
        SmsDbContext db,
        Letter letter,
        string reason,
        ConversationEntry? thread,
        CancellationToken ct
    )
    {
        var phone = await store.Phone(db, ct);
        var owner = phone?.Digest == letter.Receipt.Sender;
        var participant = owner
            ? null
            : await db
                .Participants.Where(row => row.Digest == letter.Receipt.Sender && row.RemovedUtc == null)
                .Select(row => (Guid?)row.Id)
                .SingleOrDefaultAsync(ct);
        Keep(
            db,
            letter,
            MessageEntry.Unmatched,
            owner ? MessageEntry.Owner : MessageEntry.Participant,
            thread,
            participant,
            reason
        );
        if (thread != null)
        {
            thread.NeedsReview = true;
        }
        if (owner)
        {
            await notices.Answer(
                db,
                letter.Key,
                letter.Receipt.Id,
                await store.Current(db, ct),
                phone!,
                thread,
                // They may have asked in other words for no more messages.
                (introduce, _) =>
                    WordingRules.Nothing(introduce || ControlRules.Read(letter.Payload.Text).Clear),
                ct
            );
        }
    }
}
