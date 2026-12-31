using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Projections;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Business.Conversation.Sms.Receive;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms;

// Text messages in the shared steps. The phone that a message came from says who wrote it. Only a conversation in which a
// message went from the present number of the user to exactly that phone can be meant, so the phone, the number and the user
// are certain before anybody looks at the words.
internal sealed class SmsChannel(
    SmsStore store,
    MessageThreads threads,
    Matters matters,
    MessagePreferences preferences,
    SmsPolicy policy,
    SmsNotices notices,
    SmsComposer composer,
    SmsOutbox outbox,
    IFileVault vault,
    TimeProvider clock
) : IMessageChannel
{
    // For how long a text of the user can answer a message. DONE never completes the task of a reminder from last week.
    private static readonly TimeSpan AnswerTime = TimeSpan.FromHours(72);

    // People who write first fill at most half of the list, so that nobody can keep the user from texting somebody new.
    private const int MaxListed = SmsLimits.MaxParticipants / 2;

    public string Id => MessageChannels.Sms;

    public bool ActionsOn => policy.ActionsOn;

    public bool Frequent => false;

    public Task Prepare(MessagesDbContext db, ReceiptEntry receipt, CancellationToken ct) =>
        Task.CompletedTask;

    public async Task<string?> ReplayProblem(MessagesDbContext db, ReplayRun replay, CancellationToken ct)
    {
        var receipt = replay.Receipt!;
        if (policy.Stopped)
        {
            return "stopped";
        }
        var phone = await store.Phone(db, ct);
        var route = await store.Current(db, ct);
        if (phone == null || phone.Id != replay.AccountId || phone.VerifiedUtc > receipt.CreatedUtc)
        {
            return "phone_changed";
        }
        if (
            route == null
            || route.Assignment.Id != receipt.AssignmentId
            || route.Assignment.SuspendedUtc != null
            || route.Line.Status != LineEntry.Active
        )
        {
            return "number_changed";
        }
        if (receipt.Control != null || receipt.State != ReceiptEntry.Done)
        {
            return "control";
        }
        return null;
    }

    // The words stay with the receipt as well until it is finished, sealed with the key of the installation.
    public async Task<Letter?> Take(
        MessagesDbContext db,
        ReceiptEntry receipt,
        UserKey key,
        CancellationToken ct,
        ReplayRun? replay
    )
    {
        if (replay != null)
        {
            if (await ReplayProblem(db, replay, ct) is { } problem)
            {
                return replay.Skip(problem);
            }
            var saved = await db.Messages.SingleOrDefaultAsync(
                row => row.Id == replay.MessageId && row.ReceiptId == receipt.Id,
                ct
            );
            if (saved == null)
            {
                return replay.Skip("missing");
            }
            var original = await Open(db, receipt, saved, key, ct);
            replay.Kept = true;
            replay.ExistingConversation = saved.ConversationId != null;
            replay.Verified = original.Owner;
            if (original.Participant?.BlockedUtc != null)
            {
                return replay.Skip("blocked");
            }
            if (
                (saved.Leg == MessageEntry.Owner) != original.Owner
                || saved.ParticipantId != original.Participant?.Id
            )
            {
                return replay.Skip("changed");
            }
            return original;
        }
        var payload = SmsPayload.Open(vault, receipt.Id, receipt.Payload!);
        var prices = policy.Prices;
        var id = Guid.NewGuid();
        var (owner, participant) = await Writer(db, receipt, ct);
        var message = new MessageEntry
        {
            Id = id,
            UserId = db.UserScope,
            Channel = MessageChannels.Sms,
            ParticipantId = participant?.Id,
            ReceiptId = receipt.Id,
            Direction = MessageEntry.In,
            Leg = owner ? MessageEntry.Owner : MessageEntry.Participant,
            Kind = MessageEntry.Unmatched,
            Body = key.SealBody(id, payload.Text),
            State = MessageStates.Received,
            Segments = receipt.Segments,
            Currency = prices.Currency,
            EstimateMicros = receipt.Segments * prices.Inbound,
            Source = MessageHistory.Source,
            Version = 1,
            CreatedUtc = receipt.CreatedUtc,
            UpdatedUtc = clock.GetUtcNow(),
        };
        db.Messages.Add(message);
        return Letter(receipt, payload, key, message, owner, participant);
    }

    public async Task<Letter> Open(
        MessagesDbContext db,
        ReceiptEntry receipt,
        MessageEntry message,
        UserKey key,
        CancellationToken ct
    )
    {
        var (owner, participant) = await Writer(db, receipt, ct);
        if (receipt.Payload == null)
        {
            return new(
                receipt,
                message,
                key,
                key.OpenBody(message.Id, message.Body),
                message.Reason == "file" ? 1 : 0,
                owner,
                participant,
                null
            );
        }
        return Letter(
            receipt,
            SmsPayload.Open(vault, receipt.Id, receipt.Payload!),
            key,
            message,
            owner,
            participant
        );
    }

    private static Letter Letter(
        ReceiptEntry receipt,
        SmsPayload payload,
        UserKey key,
        MessageEntry message,
        bool owner,
        ParticipantEntry? participant
    ) =>
        new(receipt, message, key, payload.Text, payload.Files, owner, participant, payload.From)
        {
            Answered = payload.Answered,
        };

    // The phone alone says who wrote: the user, or a person on their list.
    private async Task<(bool Owner, ParticipantEntry? Participant)> Writer(
        MessagesDbContext db,
        ReceiptEntry receipt,
        CancellationToken ct
    ) =>
        (await store.Phone(db, ct))?.Digest == receipt.Sender
            ? (true, null)
            : (
                false,
                await db.Participants.SingleOrDefaultAsync(
                    row =>
                        row.Channel == MessageChannels.Sms
                        && row.Digest == receipt.Sender
                        && row.RemovedUtc == null,
                    ct
                )
            );

    public async Task<Found> Find(MessagesDbContext db, Letter letter, CancellationToken ct)
    {
        var phone = await store.Phone(db, ct);
        var zone = LocalTime.Find(phone?.Zone) ?? TimeZoneInfo.Utc;
        var sent = await Sent(
            db,
            letter.Receipt,
            letter.Owner ? clock.GetUtcNow() - AnswerTime : null,
            letter.Replay == null ? null : letter.Receipt.CreatedUtc,
            ct
        );
        return new(
            letter.Owner,
            phone?.Commands ?? false,
            await preferences.For(db, phone, ct),
            zone,
            await matters.Open(db, letter.Key, sent, letter.Owner, zone, ct)
        );
    }

    public async Task<PreferenceRules.Effective> Choices(
        MessagesDbContext db,
        Letter letter,
        CancellationToken ct
    ) => await preferences.For(db, await store.Phone(db, ct), ct);

    // When the last message of each conversation went to this phone, and when it was written, for two that went together.
    // One whose outcome is unknown may have arrived.
    private static Task<Dictionary<Guid, (DateTimeOffset Utc, DateTimeOffset CreatedUtc)>> Sent(
        MessagesDbContext db,
        ReceiptEntry receipt,
        DateTimeOffset? since,
        DateTimeOffset? until,
        CancellationToken ct
    ) =>
        db
            .Dispatches.Where(order =>
                order.AssignmentId == receipt.AssignmentId
                && order.Destination == receipt.Sender
                && order.Use != SmsPolicy.Control
                && order.State != DispatchEntry.Queued
                && order.State != DispatchEntry.Claimed
            )
            .Join(
                db.Messages.Where(message =>
                    message.ConversationId != null
                    && (
                        message.State == MessageStates.Pending
                        || message.State == MessageStates.Accepted
                        || message.State == MessageStates.Sent
                        || message.State == MessageStates.Delivered
                        || message.State == MessageStates.Unknown
                    )
                ),
                order => order.Id,
                message => message.Id,
                (order, message) =>
                    new
                    {
                        Thread = message.ConversationId!.Value,
                        Utc = message.AcceptedUtc ?? message.UpdatedUtc,
                        message.CreatedUtc,
                    }
            )
            .Where(row => (since == null || row.Utc >= since) && (until == null || row.Utc <= until))
            .GroupBy(row => row.Thread)
            .Select(group => new
            {
                group.Key,
                Utc = group.Max(row => row.Utc),
                CreatedUtc = group.Max(row => row.CreatedUtc),
            })
            .ToDictionaryAsync(row => row.Key, row => (row.Utc, row.CreatedUtc), ct);

    // The phone, the number and the consent, which can all change while a text waits or is read.
    public async Task<(Access? Access, string? Problem)> Allowed(
        MessagesDbContext db,
        Letter letter,
        CancellationToken ct
    )
    {
        var phone = await store.Phone(db, ct);
        if (phone == null || phone.Digest != letter.Receipt.Sender)
        {
            return (null, "phone_changed");
        }
        var route = await store.Current(db, ct);
        if (
            route == null
            || route.Assignment.Id != letter.Receipt.AssignmentId
            || route.Assignment.SuspendedUtc != null
            || route.Line.Status != LineEntry.Active
        )
        {
            return (null, "number_changed");
        }
        return await notices.Commands(db, route, phone, ct)
            ? (new SmsAccess(phone, route, LocalTime.Find(phone.Zone) ?? TimeZoneInfo.Utc), null)
            : (null, "commands_off");
    }

    // Somebody who wrote first gets a free conversation and joins the list of people.
    public async Task<(ConversationEntry? Thread, ParticipantEntry? Participant, string? Problem)> Begin(
        MessagesDbContext db,
        Letter letter,
        CancellationToken ct
    )
    {
        var route = await store.Current(db, ct);
        if (route == null || route.Assignment.Id != letter.Receipt.AssignmentId)
        {
            return (null, null, "number_changed");
        }
        var participant = letter.Participant;
        if (participant == null)
        {
            (participant, var problem) = await Meet(db, letter, ct);
            if (problem != null)
            {
                return (null, null, problem);
            }
        }
        return (await threads.OpenFree(db, letter.Key, route, participant, ct), participant, null);
    }

    public async Task<ConversationEntry> Notes(
        MessagesDbContext db,
        Letter letter,
        Access access,
        CancellationToken ct
    ) => await threads.OpenFree(db, letter.Key, ((SmsAccess)access).Route, null, ct);

    // Puts the sender on the list, or says why that is not possible. A company that writes under a name has one already.
    private async Task<(ParticipantEntry? Participant, string? Problem)> Meet(
        MessagesDbContext db,
        Letter letter,
        CancellationToken ct
    )
    {
        if (letter.From is not { } number)
        {
            return (null, "closed");
        }
        if (
            await db.Participants.CountAsync(
                row => row.Channel == MessageChannels.Sms && row.RemovedUtc == null,
                ct
            ) >= MaxListed
        )
        {
            return (null, "list_full");
        }
        var id = Guid.NewGuid();
        var now = clock.GetUtcNow();
        var added = new ParticipantEntry
        {
            Id = id,
            UserId = db.UserScope,
            Channel = MessageChannels.Sms,
            Name = letter.Key.SealName(id, number.Any(char.IsLetter) ? number : ""),
            Address = letter.Key.SealAddress(id, number),
            Digest = letter.Receipt.Sender,
            Language = WordingRules.English,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
        };
        db.Participants.Add(added);
        return (added, null);
    }

    // Only somebody whom the user texted before is told on the user's own phone and waits for a review, so that nobody else
    // can make it ring.
    public async Task<bool> Expected(
        MessagesDbContext db,
        Letter letter,
        ConversationEntry? thread,
        CancellationToken ct
    ) =>
        thread != null
        || (
            await store.Current(db, ct) is { } route
            && await store.Introduced(db, route.Line, letter.Receipt.Sender, ct)
        );

    public async Task Announce(
        MessagesDbContext db,
        UserKey key,
        MessageEntry message,
        ConversationEntry thread,
        CancellationToken ct
    )
    {
        if (
            await store.Current(db, ct) is { } route
            && route.Assignment.Id == thread.AssignmentId
            && await db.Participants.SingleOrDefaultAsync(
                row => row.Id == message.ParticipantId && row.RemovedUtc == null && row.BlockedUtc == null,
                ct
            )
                is { } participant
        )
        {
            await notices.Add(db, key, message, route, thread, participant, ct);
        }
    }

    public async Task Answer(
        MessagesDbContext db,
        UserKey key,
        Guid receipt,
        ConversationEntry? thread,
        Func<bool, bool, string> words,
        CancellationToken ct
    )
    {
        if (await store.Phone(db, ct) is { } phone)
        {
            await notices.Answer(db, key, receipt, await store.Current(db, ct), phone, thread, words, ct);
        }
    }

    // Writing it on the verified phone is the approval to send these words from the same number. The user may have moved the
    // appointment before they answered, and the conversation goes on about the present time.
    public async Task<string?> Relay(
        MessagesDbContext db,
        Letter letter,
        Access access,
        ConversationEntry thread,
        PlannerItem? item,
        ParticipantEntry participant,
        string words,
        CancellationToken ct
    )
    {
        var route = ((SmsAccess)access).Route;
        await threads.Continue(db, letter.Key, route, thread, item, ct);
        var answer = await composer.Open(
            db,
            letter.Key,
            item,
            participant,
            thread,
            TextRules.Clean(words),
            false,
            letter.Receipt.Id.ToString("N"),
            ct
        );
        var kept = composer.Preview(answer).Problem;
        if (kept != null)
        {
            outbox.Draft(db, letter.Key, thread, answer, kept);
        }
        else
        {
            outbox.Send(db, letter.Key, route, thread, answer, $"reply:{letter.Receipt.Id:N}");
        }
        return kept;
    }

    public ReminderRules.Settings? Reminder(Access access, ReminderEntry reminder) =>
        SmsReminderWay.For(((SmsAccess)access).Phone).Before(reminder.LeadMinutes);

    // A text with a code of another person never reaches OpenAI. What the user notes is sorted without the code in it.
    public async Task<(SortJob? Job, string? Problem)> Sort(
        MessagesDbContext db,
        MessageEntry message,
        UserKey key,
        CancellationToken ct
    )
    {
        if (await store.Phone(db, ct) is not { } phone)
        {
            return (null, "disconnected");
        }
        var words = key.OpenBody(message.Id, message.Body);
        if (words.Length == 0)
        {
            return (null, "no_text");
        }
        if (message.Leg == MessageEntry.Participant && CodeRules.Has(words))
        {
            return (null, "code");
        }
        var person = await db
            .Participants.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == message.ParticipantId, ct);
        if (person?.BlockedUtc != null || person?.RemovedUtc != null)
        {
            return (null, "blocked");
        }
        var allows = await preferences.For(db, phone, ct);
        var origin = SmsViews.Origin(message)!;
        var job = new SortJob(
            message.Leg == MessageEntry.Owner ? CodeRules.Without(words).Text : words,
            person == null ? null : key.OpenName(person.Id, person.Name),
            person?.Digest,
            allows,
            LocalTime.Find(phone.Zone) ?? TimeZoneInfo.Utc,
            allows.TaskListId ?? "@default",
            origin.Provider,
            origin.ExternalId,
            null,
            null
        );
        return (job, null);
    }

    public OpenAiPrompt SortPrompt(
        SortJob job,
        IReadOnlyList<PlannerItem> entries,
        IReadOnlySet<(string Kind, string Id)> own,
        IReadOnlyList<MatterRules.Line> said,
        DateTimeOffset sent
    ) => SortingRules.Prompt(job.Words, job.Writer, entries, own, said, sent, job.Zone);

    public SortingRules.Decision ParseSort(string answer, int entries, DateOnly today) =>
        SortingRules.Parse(answer, entries, today);

    public string Describe(SortJob job, SortingRules.Decision decision) => SortingRules.Description(decision);

    public Task<PlannerItem?> Repeated(SortJob job, SortingRules.Decision decision, CancellationToken ct) =>
        Task.FromResult<PlannerItem?>(null);
}
