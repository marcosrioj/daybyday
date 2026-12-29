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
    // An answer can still come some days after an appointment. A conversation without a date lasts a month.
    private static readonly TimeSpan After = TimeSpan.FromDays(3);
    private static readonly TimeSpan WithoutDate = TimeSpan.FromDays(30);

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

    // An open conversation follows its record: the title, the time and the version are those that the next message is about.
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
                ItemVersion = item.Version,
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
        thread.ItemVersion = item.Version;
        thread.Facts = facts;
        thread.StartUtc = item.StartUtc;
        thread.ItemDate = item.Date;
        thread.ExpiresUtc = Expires(item, now);
        thread.UpdatedUtc = now;
        return thread;
    }

    private static DateTimeOffset Expires(SmsItem item, DateTimeOffset now)
    {
        var end = item.EndUtc
            ?? item.StartUtc
            ?? (
                item.Date is { } date
                    ? new DateTimeOffset(date.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
                    : null
            );
        return end is { } known && known + After > now ? known + After : now + WithoutDate;
    }
}
