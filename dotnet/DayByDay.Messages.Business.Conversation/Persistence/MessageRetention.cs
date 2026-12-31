using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Persistence;

internal static class MessageRetention
{
    public const int DefaultDays = 7;

    public static async Task<int> Days(MessagesDbContext db, CancellationToken ct) =>
        await db
            .Preferences.Where(row => row.Channel == "")
            .Select(row => row.UnlinkedKeepDays)
            .SingleOrDefaultAsync(ct)
        ?? DefaultDays;

    // The worker uses exactly the same deadline to find idle accounts and to remove messages under the user lock.
    // A replay leaves the original outcomes alone. A skipped or failed first attempt starts no clock.
    public static IQueryable<MessageEntry> Expired(MessagesDbContext db, DateTimeOffset now)
    {
        var linked = ConversationLinks.Linked(db, db.Conversations);
        var sorted = db.Outcomes.Where(step =>
            step.Stage == MessageStages.Sorting
            && step.Actor == OutcomeEntry.Ai
            && (
                step.Status == MessageResults.Ignored
                || step.Status == MessageResults.Offered
                || step.Status == MessageResults.Suggested
            )
        );
        return (
            from message in db.Messages
            where
                message.Direction == MessageEntry.In
                && message.Effect != MessageEntry.Applied
                && message.Effect != MessageEntry.Created
                && message.Effect != MessageEntry.Linked
                && !linked.Any(thread =>
                    thread.UserId == message.UserId && thread.Id == message.ConversationId
                )
            join choice in db.Preferences.Where(row => row.Channel == "")
                on message.UserId equals choice.UserId
                into choices
            from choice in choices.DefaultIfEmpty()
            join step in sorted
                on new { message.UserId, MessageId = message.Id } equals new { step.UserId, step.MessageId }
                into steps
            from step in steps.DefaultIfEmpty()
            where
                (message.ReprocessedSortUtc ?? step.FinishedUtc)
                <= now.AddDays(-(choice.UnlinkedKeepDays ?? DefaultDays))
            select message
        );
    }
}
