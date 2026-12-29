using DayByDay.Models.Sms.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Receive;

// What a text that arrived can be about. Only a message that went from the present number of the user to exactly this phone
// counts, so the phone, the number and the user are certain before anybody looks at the words.
internal sealed class SmsMatters(SmsStore store, SmsItems items, TimeProvider clock)
{
    // The newest ones. Nobody answers a message that lies further back without saying which one.
    private const int Most = 10;
    private const int LastMessages = 4;

    // For how long a text of the user can answer a message. DONE never completes the task of a reminder from last week.
    private static readonly TimeSpan AnswerTime = TimeSpan.FromHours(72);

    // User says that the text is from the user's own phone. Commands, Reading and Sorting are what the user chose, and the
    // newest matter comes first.
    public sealed record Found(
        bool User,
        bool Commands,
        bool Reading,
        bool Sorting,
        TimeZoneInfo Zone,
        IReadOnlyList<MatterRules.Matter> Matters
    );

    public async Task<Found> Find(SmsDbContext db, SmsReceipts.Letter letter, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var phone = await store.Phone(db, ct);
        var user = phone?.Digest == letter.Receipt.Sender;
        var zone = LocalTime.Find(phone?.Zone) ?? TimeZoneInfo.Utc;
        var sent = await Sent(db, letter.Receipt, user ? now - AnswerTime : null, ct);
        var ids = sent.Keys.ToArray();
        // Also the ones that are closed. The writer may still answer one of them, and their text is about no other then.
        var threads = await db
            .Conversations.AsNoTracking()
            .Where(row => ids.Contains(row.Id))
            .ToArrayAsync(ct);
        var newest = threads
            .OrderByDescending(row => sent[row.Id])
            .ThenBy(row => row.Id)
            .Take(Most)
            .ToArray();
        var linked = await items.Linked(db, [.. newest.Select(row => row.Id)], ct);
        var matters = new List<MatterRules.Matter>();
        foreach (var thread in newest)
        {
            var closed = thread.State != ConversationEntry.Open || thread.ExpiresUtc <= now;
            var matter = await Open(db, letter, thread, user, sent[thread.Id].Utc, closed, zone, ct);
            matters.Add(
                matter with
                {
                    Linked =
                    [
                        .. linked[thread.Id]
                            .Select(row => new MatterRules.Link(
                                row.Kind == ConversationEntry.Task,
                                row.Title
                            )),
                    ],
                }
            );
        }
        return new(
            user,
            phone?.Commands ?? false,
            phone?.Reading ?? false,
            phone?.Sorting ?? false,
            zone,
            matters
        );
    }

    // When the last message of each conversation went to this phone, and when it was written, for two that went together.
    // One whose outcome is unknown may have arrived.
    private static Task<Dictionary<Guid, (DateTimeOffset Utc, DateTimeOffset CreatedUtc)>> Sent(
        SmsDbContext db,
        ReceiptEntry receipt,
        DateTimeOffset? since,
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
                        message.State == SmsStates.Pending
                        || message.State == SmsStates.Accepted
                        || message.State == SmsStates.Sent
                        || message.State == SmsStates.Delivered
                        || message.State == SmsStates.Unknown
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
            .Where(row => since == null || row.Utc >= since)
            .GroupBy(row => row.Thread)
            .Select(group => new
            {
                group.Key,
                Utc = group.Max(row => row.Utc),
                CreatedUtc = group.Max(row => row.CreatedUtc),
            })
            .ToDictionaryAsync(row => row.Key, row => (row.Utc, row.CreatedUtc), ct);

    private async Task<MatterRules.Matter> Open(
        SmsDbContext db,
        SmsReceipts.Letter letter,
        ConversationEntry thread,
        bool user,
        DateTimeOffset sent,
        bool closed,
        TimeZoneInfo zone,
        CancellationToken ct
    )
    {
        var key = letter.Key;
        var reminder = thread.Kind == ConversationEntry.Personal;
        var item = await items.Find(thread.ItemKind, thread.ItemId, ct);
        var person = await db
            .Participants.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == thread.ParticipantId, ct);
        var last = await db
            .Messages.AsNoTracking()
            .Where(row =>
                row.ConversationId == thread.Id
                && row.Leg == MessageEntry.Participant
                && row.State != SmsStates.Draft
            )
            .OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.Id)
            .Take(LastMessages)
            .ToArrayAsync(ct);
        return new(
            thread.Id,
            reminder,
            sent,
            closed,
            !closed
                && (
                    reminder ? item is { Completed: false } && items.Facts(item) == thread.Facts
                    : user ? thread.NeedsReview
                    : thread.ConfirmedUtc == null && item != null && items.Facts(item) == thread.Facts
                ),
            thread.ItemKind == ConversationEntry.Task,
            item is { Simple: true },
            key.OpenTitle(thread.Id, thread.Title),
            WordingRules.When(thread.StartUtc, thread.ItemDate, zone, WordingRules.English),
            thread.StartUtc != null,
            person == null ? "" : key.OpenName(person.Id, person.Name),
            [
                .. last.Reverse()
                    .Select(row => new MatterRules.Line(
                        row.Direction == MessageEntry.Out,
                        Said(key.OpenBody(row.Id, row.Body), row.Direction)
                    )),
            ]
        )
        {
            Free = thread.ItemKind == null,
        };
    }

    // OpenAI reads these to understand the next text. It never gets a code that somebody sent.
    private static string Said(string text, string direction) =>
        direction == MessageEntry.In ? CodeRules.Hide(text) : text;
}
