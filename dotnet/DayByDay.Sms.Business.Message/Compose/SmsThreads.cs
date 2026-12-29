using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Compose;

// Finds, starts and continues the open conversation of a person and an item, or the free one of somebody who wrote first. The
// caller saves.
internal sealed class SmsThreads(SmsItems items, TimeProvider clock)
{
    // People go on writing after an appointment, and some answer late. A conversation lasts this long after the last of its
    // appointments and after its last message.
    private static readonly TimeSpan After = TimeSpan.FromDays(30);

    // Some people give what they will do some day the last date of the calendar.
    private static readonly DateTimeOffset Last = DateTimeOffset.MaxValue - After;

    // The open conversation that began with this item.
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

    // The conversation in which the next message to this person about this item goes on, or null when it starts a new one:
    // the one that began with the item, else the last one with the person that is linked to it. Another conversation about
    // the same thing would only make it harder to tell what an answer means.
    public Task<ConversationEntry?> Current(
        SmsDbContext db,
        SmsStore.Route route,
        SmsItem item,
        Guid? participant,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        return db
            .Conversations.Where(row =>
                row.State == ConversationEntry.Open
                && row.ParticipantId == participant
                && row.AssignmentId == route.Assignment.Id
                && row.ExpiresUtc > now
                && (
                    (row.ItemKind == item.Kind && row.ItemId == item.Id)
                    || (
                        row.Kind == ConversationEntry.Guest
                        && row.IntroducedUtc != null
                        && db.Links.Any(link =>
                            link.ConversationId == row.Id
                            && link.ItemKind == item.Kind
                            && link.ItemId == item.Id
                        )
                    )
                )
            )
            .OrderByDescending(row => row.ItemKind == item.Kind && row.ItemId == item.Id)
            .ThenByDescending(row => row.UpdatedUtc)
            .ThenBy(row => row.Id)
            .FirstOrDefaultAsync(ct);
    }

    // What the next message of a conversation is about: the item with which it began. A conversation that goes on after the
    // user deleted that one is about the first of its other items. Null when none is left, and for a free conversation,
    // whose messages are about nothing but the words before them.
    public async Task<SmsItem?> About(SmsDbContext db, ConversationEntry thread, CancellationToken ct)
    {
        if (thread.ItemKind == null)
        {
            return null;
        }
        if (await items.Find(thread.ItemKind, thread.ItemId, ct) is { } first)
        {
            return first;
        }
        if (thread.IntroducedUtc != null)
        {
            foreach (var link in (await items.Linked(db, [thread.Id], ct))[thread.Id])
            {
                if (await items.Find(link.Kind, link.Id, ct) is { Series: false } item)
                {
                    return item;
                }
            }
        }
        return null;
    }

    public async Task<ConversationEntry> Open(
        SmsDbContext db,
        UserKey key,
        SmsStore.Route route,
        SmsItem item,
        ParticipantEntry? participant,
        CancellationToken ct
    )
    {
        if (await Current(db, route, item, participant?.Id, ct) is { } thread)
        {
            await Follow(
                db,
                key,
                thread,
                Began(thread, item) ? item : await items.Find(thread.ItemKind, thread.ItemId, ct),
                ct
            );
            return thread;
        }
        var now = clock.GetUtcNow();
        if (await Find(db, item, participant?.Id, ct) is { } earlier)
        {
            // It belongs to an earlier number, or its time is over.
            earlier.State = ConversationEntry.Closed;
            earlier.UpdatedUtc = now;
            await db.SaveChangesAsync(ct);
        }
        thread = Begin(db, key, route, participant, item, now);
        Extend(thread, End(item.EndUtc, item.StartUtc, item.Date));
        return thread;
    }

    // The conversation for a text that belongs to no other one: with a person who wrote first, or the notes of the user
    // from their own phone when there is no participant. It goes on for as long as it is open.
    public async Task<ConversationEntry> OpenFree(
        SmsDbContext db,
        UserKey key,
        SmsStore.Route route,
        ParticipantEntry? participant,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        var person = participant?.Id;
        var thread = await db.Conversations.SingleOrDefaultAsync(
            row => row.State == ConversationEntry.Open && row.ItemKind == null && row.ParticipantId == person,
            ct
        );
        if (thread != null && thread.AssignmentId == route.Assignment.Id && thread.ExpiresUtc > now)
        {
            return thread;
        }
        if (thread != null)
        {
            thread.State = ConversationEntry.Closed;
            thread.UpdatedUtc = now;
            await db.SaveChangesAsync(ct);
        }
        return Begin(db, key, route, participant, null, now);
    }

    // Whoever wrote first needs no invitation.
    private ConversationEntry Begin(
        SmsDbContext db,
        UserKey key,
        SmsStore.Route route,
        ParticipantEntry? participant,
        SmsItem? item,
        DateTimeOffset now
    )
    {
        var id = Guid.NewGuid();
        var thread = new ConversationEntry
        {
            Id = id,
            UserId = db.UserScope,
            Kind = participant == null ? ConversationEntry.Personal : ConversationEntry.Guest,
            ParticipantId = participant?.Id,
            AssignmentId = route.Assignment.Id,
            ItemKind = item?.Kind,
            ItemId = item?.Id,
            Title = key.SealTitle(id, item?.Title ?? ""),
            StartUtc = item?.StartUtc,
            ItemDate = item?.Date,
            Facts = item == null ? "" : items.Facts(item),
            State = ConversationEntry.Open,
            IntroducedUtc = item == null && participant != null ? now : null,
            Version = 1,
            ExpiresUtc = now + After,
            CreatedUtc = now,
            UpdatedUtc = now,
        };
        db.Conversations.Add(thread);
        return thread;
    }

    // The next message goes into this conversation or nowhere. Item is what it is about, or null in a free one.
    public async Task Continue(
        SmsDbContext db,
        UserKey key,
        SmsStore.Route route,
        ConversationEntry thread,
        SmsItem? item,
        CancellationToken ct
    )
    {
        if (
            thread.State != ConversationEntry.Open
            || thread.AssignmentId != route.Assignment.Id
            || thread.ExpiresUtc <= clock.GetUtcNow()
        )
        {
            throw SmsComposer.Blocked("closed");
        }
        await Follow(db, key, thread, item != null && Began(thread, item) ? item : null, ct);
    }

    // A conversation lasts for some time after a message of the other person too, and after an appointment that the user
    // links to it.
    public static void Extend(ConversationEntry thread, DateTimeOffset? moment)
    {
        if (moment is { } time && thread.ExpiresUtc - After < time)
        {
            thread.ExpiresUtc = (time < Last ? time : Last) + After;
        }
    }

    // When an item is over. A task or event without a date never is.
    public static DateTimeOffset? End(DateTimeOffset? end, DateTimeOffset? start, DateOnly? date) =>
        end
        ?? start
        ?? (
            date is { } day
                ? new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
                    + (day < DateOnly.MaxValue ? TimeSpan.FromDays(1) : TimeSpan.Zero)
                : null
        );

    private static bool Began(ConversationEntry thread, SmsItem item) =>
        thread.ItemKind == item.Kind && thread.ItemId == item.Id;

    // An open conversation follows the record with which it began: the title and the time are those that the next message is
    // about. First is null when that record is gone, or when there never was one. The conversation then keeps what its
    // messages said.
    private async Task Follow(
        SmsDbContext db,
        UserKey key,
        ConversationEntry thread,
        SmsItem? first,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        thread.UpdatedUtc = now;
        thread.ExpiresUtc = now + After;
        foreach (var link in (await items.Linked(db, [thread.Id], ct))[thread.Id])
        {
            Extend(thread, End(link.EndUtc, link.StartUtc, link.Date));
        }
        if (first == null)
        {
            return;
        }
        var facts = items.Facts(first);
        if (thread.Facts != facts)
        {
            // A confirmation was about the earlier time.
            thread.Title = key.SealTitle(thread.Id, first.Title);
            thread.ConfirmedUtc = null;
        }
        thread.Facts = facts;
        thread.StartUtc = first.StartUtc;
        thread.ItemDate = first.Date;
        Extend(thread, End(first.EndUtc, first.StartUtc, first.Date));
    }
}
