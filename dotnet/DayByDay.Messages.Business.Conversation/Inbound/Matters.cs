using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Inbound;

// Describes the conversations that a message can be about, for the rules and for OpenAI. Which ones those are is certain
// before anybody looks at the words, and only the channel can tell that.
internal sealed class Matters(PlannerItems items, TimeProvider clock)
{
    // The newest ones. Nobody answers a message that lies further back without saying which one.
    private const int Most = 10;
    private const int LastMessages = 4;

    // When the last message of each conversation went to the writer, and when it was written, for two that went together.
    // Reminded is the one in which they answer a reminder, whoever else is in it by now.
    public async Task<IReadOnlyList<MatterRules.Matter>> Open(
        MessagesDbContext db,
        UserKey key,
        Dictionary<Guid, (DateTimeOffset Utc, DateTimeOffset CreatedUtc)> sent,
        bool user,
        TimeZoneInfo zone,
        CancellationToken ct,
        Guid? reminded = null
    )
    {
        var now = clock.GetUtcNow();
        var ids = sent.Keys.ToArray();
        // Also the ones that are closed. The writer may still answer one of them, and their message is about no other then.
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
            var reminder = thread.Kind == ConversationEntry.Personal || thread.Id == reminded;
            var matter = await Of(db, key, thread, user, reminder, sent[thread.Id].Utc, closed, zone, ct);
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
        return matters;
    }

    private async Task<MatterRules.Matter> Of(
        MessagesDbContext db,
        UserKey key,
        ConversationEntry thread,
        bool user,
        bool reminder,
        DateTimeOffset sent,
        bool closed,
        TimeZoneInfo zone,
        CancellationToken ct
    )
    {
        var item = await items.Find(thread.ItemKind, thread.ItemId, ct);
        var person = await db
            .Participants.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == thread.ParticipantId, ct);
        var last = await db
            .Messages.AsNoTracking()
            .Where(row =>
                row.ConversationId == thread.Id
                && row.Leg == MessageEntry.Participant
                && row.State != MessageStates.Draft
            )
            .OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.Id)
            .Take(LastMessages)
            .ToArrayAsync(ct);
        // The title of a text conversation is the one that its last message told. An email has a subject, which another person
        // can have written, so the task or event says its title itself.
        var email = thread.Channel == MessageChannels.Email;
        var title = key.OpenTitle(thread.Id, thread.Title);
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
            email ? item?.Title ?? "" : title,
            WordingRules.When(thread.StartUtc, thread.ItemDate, zone, WordingRules.English),
            thread.StartUtc != null,
            person == null ? "" : key.OpenName(person.Id, person.Name),
            [
                .. last.Reverse()
                    .Select(row => new MatterRules.Line(
                        row.Direction == MessageEntry.Out,
                        Said(row, key.OpenBody(row.Id, row.Body))
                    )),
            ]
        )
        {
            Free = email ? item == null : thread.ItemKind == null,
            Subject = email && !reminder ? CodeRules.Safe(thread.Channel, title) : "",
        };
    }

    // OpenAI reads these to understand the next message. It never gets a code, whoever sent it.
    private static string Said(MessageEntry row, string text) =>
        CodeRules.Safe(row.Channel, WrittenRules.Words(row.Channel, text));
}
