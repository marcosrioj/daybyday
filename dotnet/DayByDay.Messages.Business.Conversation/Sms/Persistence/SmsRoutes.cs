using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Persistence;

// Gives a number to a user and takes it back.
internal sealed class SmsRoutes(MessageOrders orders, SmsPolicy policy, TimeProvider clock)
{
    // Takes a number from its user. The next user gets another generation, and nobody gets it before the quarantine ends.
    // The caller holds the lock of the messaging service.
    public async Task Release(MessagesDbContext db, AssignmentEntry assignment, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await orders.Cancel(
            db,
            new(Assignment: assignment.Id),
            MessageStates.Cancelled,
            "number_changed",
            ct
        );
        await db
            .Conversations.Where(row =>
                row.AssignmentId == assignment.Id && row.State == ConversationEntry.Open
            )
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, ConversationEntry.Closed)
                        .SetProperty(row => row.Version, row => row.Version + 1)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
        await db
            .Assignments.Where(row => row.Id == assignment.Id && row.EndedUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.EndedUtc, now), ct);
        var until = now + policy.Quarantine;
        await db
            .Lines.Where(row => row.Id == assignment.LineId && row.Generation == assignment.Generation)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Generation, row => row.Generation + 1)
                        .SetProperty(row => row.QuarantineUntilUtc, until)
                        .SetProperty(row => row.Version, row => row.Version + 1)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
    }
}
