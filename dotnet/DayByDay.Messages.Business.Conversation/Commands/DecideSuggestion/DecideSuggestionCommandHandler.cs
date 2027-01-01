using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Commands.LinkThread;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Commands.DecideSuggestion;

// The user read what a message would add to the planner or change in it, and says yes or no. The planner does it as it does
// everything else, so it stands in the history and can be undone. When the record is not what the user saw any more, nothing
// happens and they look again.
internal sealed class DecideSuggestionCommandHandler(
    MessageStore store,
    OperationContext operations,
    PlannerItems items,
    MessageChannelSet channels,
    Outcomes outcomes,
    MessageRights rights,
    ISender sender,
    ILogger<DecideSuggestionCommandHandler> logger,
    TimeProvider clock
) : IRequestHandler<DecideSuggestionCommand, bool>
{
    public async Task<bool> Handle(DecideSuggestionCommand command, CancellationToken ct)
    {
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var message = await db.Messages.SingleOrDefaultAsync(row => row.Id == command.MessageId, ct)
            ?? throw new ApiErrorException("message_missing", 404);
        rights.Require(message.Channel, MessageRights.Write);
        PlannerItem? item = null;
        if (message.Effect == MessageEntry.Offered && MessageViews.Offer(key, message) is { } offer)
        {
            if (command.Apply)
            {
                // One message makes one record, so another assistant that was faster is found here.
                var now = clock.GetUtcNow();
                var processing = offer.Processing
                    ?? await MessageProcessing.Capture(db, message, null, null, now, ct);
                using var details = operations.Describe(processing.Fields(now, reviewed: true));
                (item, _) = await items.Add(offer, ct);
            }
        }
        else if (
            message.Effect == MessageEntry.Suggested
            && MessageViews.Proposal(key, message) is { } change
        )
        {
            item = await items.Find(message.ItemKind, message.ItemId, ct);
            if (command.Apply)
            {
                if (item == null)
                {
                    throw new ApiErrorException("message_record_missing", 404);
                }
                if (item.Version != command.Version)
                {
                    throw ApiErrorException.Conflict;
                }
                var (job, _) = await channels.Of(message).Sort(db, message, key, ct);
                var zone = job?.Zone.Id ?? "UTC";
                var now = clock.GetUtcNow();
                var processing = change.Processing
                    ?? await MessageProcessing.Capture(db, message, null, null, now, ct);
                using var details = operations.Describe(processing.Fields(now, reviewed: true));
                await items.Change(item, change, zone, ct);
            }
        }
        else
        {
            throw new ApiErrorException("message_suggestion_closed", 409);
        }
        message.Effect = command.Apply ? MessageEntry.Applied : MessageEntry.Dismissed;
        message.ItemKind = item?.Kind;
        message.ItemId = item?.Id;
        message.Proposal = null;
        message.NeedsReview = false;
        message.Version++;
        message.UpdatedUtc = clock.GetUtcNow();
        await outcomes.Set(
            db,
            message,
            MessageStages.Review,
            command.Apply ? MessageResults.Applied : MessageResults.Dismissed,
            OutcomeEntry.User,
            null,
            item,
            ct
        );
        await db
            .Notifications.Where(row =>
                row.MessageId == message.Id && row.Kind == NotificationEntry.Decision && row.ReadUtc == null
            )
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.ReadUtc, clock.GetUtcNow()), ct);
        await db.SaveChangesAsync(ct);
        var waits = await db.Messages.AnyAsync(
            row => row.ConversationId == message.ConversationId && row.NeedsReview,
            ct
        );
        await db
            .Conversations.Where(row => row.Id == message.ConversationId)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.NeedsReview, waits)
                        .SetProperty(row => row.Version, row => row.Version + 1),
                ct
            );
        await transaction.CommitAsync(ct);
        if (command.Apply && item != null && message.ConversationId is { } thread)
        {
            await Link(thread, item, ct);
        }
        return true;
    }

    // The record that came from the conversation belongs to it. It stays when no more links fit.
    private async Task Link(Guid thread, PlannerItem item, CancellationToken ct)
    {
        try
        {
            await sender.Send(new LinkThreadCommand(thread, item.Kind, item.Id, true), ct);
        }
        catch (ApiErrorException error)
        {
            logger.LogWarning("A conversation was not linked ({Reason}).", error.Message);
        }
    }
}
