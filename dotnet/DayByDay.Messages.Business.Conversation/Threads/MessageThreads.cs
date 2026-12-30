using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Threads;

// Finds, starts and continues the open text conversation of a person and an item, or the free one of somebody who wrote
// first, and keeps a conversation of any channel at the present time of its item. The caller saves.
internal sealed class MessageThreads(PlannerItems items, TimeProvider clock)
{
    // People go on writing after an appointment, and some answer late. A conversation lasts this long after the last of its
    // appointments and after its last message.
    private static readonly TimeSpan After = TimeSpan.FromDays(30);

    // Some people give what they will do some day the last date of the calendar.
    private static readonly DateTimeOffset Last = DateTimeOffset.MaxValue - After;

    // The open conversation that began with this item.
    public static Task<ConversationEntry?> Find(
        MessagesDbContext db,
        PlannerItem item,
        Guid? participant,
        CancellationToken ct
    ) =>
        db.Conversations.SingleOrDefaultAsync(
            row =>
                row.Channel == MessageChannels.Sms
                && row.State == ConversationEntry.Open
                && row.ItemKind == item.Kind
                && row.ItemId == item.Id
                && row.ParticipantId == participant,
            ct
        );

    // The conversation in which the next message to this person about this item goes on, or null when it starts a new one:
    // the one that began with the item, else the last one with the person that is linked to it. Another conversation about
    // the same thing would only make it harder to tell what an answer means.
    public Task<ConversationEntry?> Current(
        MessagesDbContext db,
        SmsStore.Route route,
        PlannerItem item,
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
    public async Task<PlannerItem?> About(
        MessagesDbContext db,
        ConversationEntry thread,
        CancellationToken ct
    )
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
        MessagesDbContext db,
        UserKey key,
        SmsStore.Route route,
        PlannerItem item,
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
        MessagesDbContext db,
        UserKey key,
        SmsStore.Route route,
        ParticipantEntry? participant,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        var person = participant?.Id;
        var thread = await db.Conversations.SingleOrDefaultAsync(
            row =>
                row.Channel == MessageChannels.Sms
                && row.State == ConversationEntry.Open
                && row.ItemKind == null
                && row.ParticipantId == person,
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
        MessagesDbContext db,
        UserKey key,
        SmsStore.Route route,
        ParticipantEntry? participant,
        PlannerItem? item,
        DateTimeOffset now
    )
    {
        var id = Guid.NewGuid();
        var thread = new ConversationEntry
        {
            Id = id,
            UserId = db.UserScope,
            Channel = MessageChannels.Sms,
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
            LastUtc = now,
            CreatedUtc = now,
            UpdatedUtc = now,
        };
        db.Conversations.Add(thread);
        return thread;
    }

    // Puts a record next to a conversation. The first one of an email conversation is what it is about from then on, and the
    // user's next message in it says so to the others. A text conversation has its own from its start, or has none.
    public async Task Attach(
        MessagesDbContext db,
        ConversationEntry thread,
        PlannerItem item,
        CancellationToken ct
    )
    {
        if (Began(thread, item) || await Linked(db, thread, item.Kind, item.Id, ct) != null)
        {
            return;
        }
        if (thread is { Channel: MessageChannels.Email, ItemKind: null })
        {
            Begin(thread, item);
        }
        else
        {
            db.Links.Add(
                new()
                {
                    UserId = db.UserScope,
                    ConversationId = thread.Id,
                    ItemKind = item.Kind,
                    ItemId = item.Id,
                    CreatedUtc = clock.GetUtcNow(),
                }
            );
        }
        // An answer about a later appointment still finds the conversation. One whose time is over stays over.
        if (thread.State == ConversationEntry.Open && thread.ExpiresUtc > clock.GetUtcNow())
        {
            Extend(thread, End(item.EndUtc, item.StartUtc, item.Date));
        }
    }

    // Takes it away again. The next record of an email conversation then takes the place of the first one.
    public async Task Detach(
        MessagesDbContext db,
        ConversationEntry thread,
        string kind,
        string id,
        CancellationToken ct
    )
    {
        if (await Linked(db, thread, kind, id, ct) is { } link)
        {
            db.Links.Remove(link);
            return;
        }
        if (thread.ItemKind != kind || thread.ItemId != id)
        {
            return;
        }
        (thread.ItemKind, thread.ItemId, thread.StartUtc, thread.ItemDate) = (null, null, null, null);
        thread.Facts = "";
        thread.ConfirmedUtc = null;
        foreach (
            var next in await db
                .Links.Where(row => row.ConversationId == thread.Id)
                .OrderBy(row => row.CreatedUtc)
                .ToArrayAsync(ct)
        )
        {
            if (await items.Find(next.ItemKind, next.ItemId, ct) is { } item)
            {
                db.Links.Remove(next);
                Begin(thread, item);
                return;
            }
        }
    }

    private static Task<LinkEntry?> Linked(
        MessagesDbContext db,
        ConversationEntry thread,
        string kind,
        string id,
        CancellationToken ct
    ) =>
        db.Links.SingleOrDefaultAsync(
            row => row.ConversationId == thread.Id && row.ItemKind == kind && row.ItemId == id,
            ct
        );

    // Nobody was told about its time yet, so nobody can confirm it.
    private static void Begin(ConversationEntry thread, PlannerItem item)
    {
        thread.ItemKind = item.Kind;
        thread.ItemId = item.Id;
        thread.StartUtc = item.StartUtc;
        thread.ItemDate = item.Date;
        thread.Facts = "";
    }

    // The next message goes into this conversation or nowhere. Item is what it is about, or null in a free one.
    public async Task Continue(
        MessagesDbContext db,
        UserKey key,
        SmsStore.Route route,
        ConversationEntry thread,
        PlannerItem? item,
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

    private static bool Began(ConversationEntry thread, PlannerItem item) =>
        thread.ItemKind == item.Kind && thread.ItemId == item.Id;

    // An open conversation follows the record with which it began: the title and the time are those that the next message is
    // about. First is null when that record is gone, or when there never was one. The conversation then keeps what its
    // messages said.
    public async Task Follow(
        MessagesDbContext db,
        UserKey key,
        ConversationEntry thread,
        PlannerItem? first,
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
            // A confirmation was about the earlier time. The title of an email conversation is its subject.
            thread.Title =
                thread.Channel == MessageChannels.Email
                    ? thread.Title
                    : key.SealTitle(thread.Id, first.Title);
            thread.ConfirmedUtc = null;
            await db
                .Members.Where(row => row.ConversationId == thread.Id && row.ConfirmedUtc != null)
                .ExecuteUpdateAsync(
                    set => set.SetProperty(row => row.ConfirmedUtc, (DateTimeOffset?)null),
                    ct
                );
        }
        thread.Facts = facts;
        thread.StartUtc = first.StartUtc;
        thread.ItemDate = first.Date;
        Extend(thread, End(first.EndUtc, first.StartUtc, first.Date));
    }
}
