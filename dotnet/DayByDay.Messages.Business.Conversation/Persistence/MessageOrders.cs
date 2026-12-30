using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// Ends messages of any channel that wait to be sent. One that is on its way already goes on, and its result decides.
internal sealed class MessageOrders(TimeProvider clock)
{
    // The answer to an opt-out goes out in any case.
    private const string Control = "control";

    // What to end. Every filter that is left out covers everything of the user.
    public sealed record Scope(
        string? Recipient = null,
        Guid? Conversation = null,
        Guid? Assignment = null,
        string? Kind = null,
        Guid? Person = null,
        Guid? Mailbox = null
    );

    // Ends the waiting messages with this state and reason.
    public async Task Cancel(
        MessagesDbContext db,
        Scope scope,
        string state,
        string reason,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        var ids = await db
            .Dispatches.Where(row =>
                (row.State == DispatchEntry.Queued || row.State == DispatchEntry.Claimed)
                && row.Use != Control
                && (scope.Recipient == null || row.Destination == scope.Recipient)
                && (scope.Assignment == null || row.AssignmentId == scope.Assignment)
                && (scope.Mailbox == null || row.MailboxId == scope.Mailbox)
            )
            .Join(
                db.Messages.Where(item =>
                    (scope.Conversation == null || item.ConversationId == scope.Conversation)
                    && (scope.Kind == null || item.Kind == scope.Kind)
                    && (scope.Person == null || item.ParticipantId == scope.Person)
                ),
                row => row.Id,
                item => item.Id,
                (row, item) => row.Id
            )
            .ToArrayAsync(ct);
        foreach (var part in ids.Chunk(500))
        {
            // A worker that already saved an attempt moved the row on, and then its result decides.
            await db
                .Dispatches.Where(row =>
                    part.Contains(row.Id)
                    && (row.State == DispatchEntry.Queued || row.State == DispatchEntry.Claimed)
                )
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, DispatchEntry.Done), ct);
            await db
                .Messages.Where(row =>
                    part.Contains(row.Id)
                    && row.State == MessageStates.Pending
                    && db.Dispatches.Any(order => order.Id == row.Id && order.State == DispatchEntry.Done)
                )
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.State, state)
                            .SetProperty(row => row.Reason, reason)
                            .SetProperty(row => row.UpdatedUtc, now),
                    ct
                );
        }
    }
}
