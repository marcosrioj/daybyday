using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Compose;

// Finds or starts the one open conversation of a person and an item. The caller saves.
internal sealed class SmsThreads(SmsItems items, TimeProvider clock)
{
    // People go on writing after an appointment, and some answer late. A conversation lasts this long after its appointment
    // and after its last message.
    private static readonly TimeSpan After = TimeSpan.FromDays(30);

    public static Task<ConversationEntry?> Find(
        SmsDbContext db,
        SmsItem item,
        Guid? participant,
        CancellationToken ct
    ) =>
        db.Conversations.SingleOrDefaultAsync(
            row =>
                row.State == ConversationEntry.Open
                && row.ItemKind == item.Kind
                && row.ItemId == item.Id
                && row.ParticipantId == participant,
            ct
        );

    // An open conversation follows its record: the title and the time are those that the next message is about.
    public async Task<ConversationEntry> Open(
        SmsDbContext db,
        UserKey key,
        SmsStore.Route route,
        SmsItem item,
        ParticipantEntry? participant,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        var facts = items.Facts(item);
        var thread = await Find(db, item, participant?.Id, ct);
        if (thread != null && (thread.AssignmentId != route.Assignment.Id || thread.ExpiresUtc <= now))
        {
            // It belongs to an earlier number, or its time is over.
            thread.State = ConversationEntry.Closed;
            thread.UpdatedUtc = now;
            await db.SaveChangesAsync(ct);
            thread = null;
        }
        if (thread == null)
        {
            var id = Guid.NewGuid();
            thread = new()
            {
                Id = id,
                UserId = db.UserScope,
                Kind = participant == null ? ConversationEntry.Personal : ConversationEntry.Guest,
                ParticipantId = participant?.Id,
                AssignmentId = route.Assignment.Id,
                ItemKind = item.Kind,
                ItemId = item.Id,
                Title = key.SealTitle(id, item.Title),
                Facts = facts,
                State = ConversationEntry.Open,
                Version = 1,
                CreatedUtc = now,
            };
            db.Conversations.Add(thread);
        }
        else if (thread.Facts != facts)
        {
            // A confirmation was about the earlier time.
            thread.Title = key.SealTitle(thread.Id, item.Title);
            thread.ConfirmedUtc = null;
        }
        thread.Facts = facts;
        thread.StartUtc = item.StartUtc;
        thread.ItemDate = item.Date;
        thread.ExpiresUtc = (End(item) is { } end && end > now ? end : now) + After;
        thread.UpdatedUtc = now;
        return thread;
    }

    // A message of the other person gives the conversation the same time as one of the user.
    public static void Extend(ConversationEntry thread, DateTimeOffset now)
    {
        if (thread.ExpiresUtc < now + After)
        {
            thread.ExpiresUtc = now + After;
        }
    }

    private static DateTimeOffset? End(SmsItem item) =>
        item.EndUtc
        ?? item.StartUtc
        ?? (
            item.Date is { } date
                ? new DateTimeOffset(date.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
                : null
        );
}
