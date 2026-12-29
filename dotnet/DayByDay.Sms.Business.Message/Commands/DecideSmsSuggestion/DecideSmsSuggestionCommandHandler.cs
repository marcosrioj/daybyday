using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Projections;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.DecideSmsSuggestion;

// The user read what a text would change in a task or an event, and says yes or no. The planner makes the change as it makes
// every other one, so it stands in the history and can be undone. When the record is not what the user saw any more, nothing
// happens and they look again.
internal sealed class DecideSmsSuggestionCommandHandler(
    SmsStore store,
    SmsItems items,
    IEventPatchService events,
    ITaskPatchService tasks,
    TimeProvider clock
) : IRequestHandler<DecideSmsSuggestionCommand, bool>
{
    public async Task<bool> Handle(DecideSmsSuggestionCommand command, CancellationToken ct)
    {
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var message = await db.Messages.SingleOrDefaultAsync(row => row.Id == command.MessageId, ct)
            ?? throw new ApiErrorException("sms_message_missing", 404);
        if (message.Effect != MessageEntry.Suggested || SmsViews.Proposal(key, message) is not { } change)
        {
            throw new ApiErrorException("sms_suggestion_closed", 409);
        }
        if (command.Apply)
        {
            var item = await items.Get(message.ItemKind, message.ItemId, ct);
            if (item.Version != command.Version)
            {
                throw ApiErrorException.Conflict;
            }
            await Change(item, change, await store.Phone(db, ct), ct);
        }
        message.Effect = command.Apply ? MessageEntry.Applied : MessageEntry.Dismissed;
        message.Proposal = null;
        message.NeedsReview = false;
        message.Version++;
        message.UpdatedUtc = clock.GetUtcNow();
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
        return true;
    }

    private Task<string> Change(
        SmsItem item,
        SortingRules.Proposal change,
        PhoneEntry? phone,
        CancellationToken ct
    )
    {
        if (item.IsTask)
        {
            var task = new TaskPatchDto { Etag = item.Version };
            if (change.Date != null)
            {
                task.DueDate = change.Date;
            }
            if (change.Note != null)
            {
                task.DescriptionAppend = change.Note;
            }
            return tasks.Patch(item.Id, task, ct);
        }
        var patch = new EventPatchDto { Etag = item.Version };
        if (change.StartUtc != null)
        {
            patch.StartUtc = change.StartUtc;
            patch.EndUtc = change.EndUtc;
            if (item.StartUtc == null)
            {
                // An event for a whole day has no time zone yet.
                patch.Zone = phone?.Zone ?? "UTC";
            }
        }
        if (change.Date != null)
        {
            patch.DueDate = change.Date;
        }
        if (change.Location != null)
        {
            patch.Location = change.Location;
        }
        if (change.Note != null)
        {
            patch.DescriptionAppend = change.Note;
        }
        return events.Patch(item.Id, patch, ct);
    }
}
