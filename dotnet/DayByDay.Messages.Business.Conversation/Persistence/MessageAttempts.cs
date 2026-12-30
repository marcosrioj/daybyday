using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// Marks an attempt whose answer was lost, whether the connection broke or the process ended. The message is not sent again.
internal static class MessageAttempts
{
    public static async Task Lose(
        MessagesDbContext db,
        Guid attempt,
        Guid dispatch,
        DateTimeOffset? nextCheck,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockAttempt(attempt, ct);
        // A callback can have arrived already. Then the outcome is known.
        var lost = await db
            .Attempts.Where(row => row.Id == attempt && row.Status == AttemptEntry.Created)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Status, AttemptEntry.Unknown)
                        .SetProperty(row => row.NextCheckUtc, nextCheck)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
        if (lost == 1)
        {
            await db
                .Dispatches.Where(row => row.Id == dispatch)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, DispatchEntry.Done), ct);
            await db
                .Messages.Where(row => row.Id == dispatch)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.State, MessageStates.Unknown)
                            .SetProperty(row => row.Reason, "no_answer")
                            .SetProperty(row => row.UpdatedUtc, now),
                    ct
                );
        }
        await transaction.CommitAsync(ct);
    }
}
