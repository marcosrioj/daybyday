using DayByDay.Models.Sms.Constants;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Persistence;

// Marks an attempt whose answer was lost, whether the connection broke or the process ended. The message is not sent again.
internal static class SmsAttempts
{
    public static async Task Lose(
        SmsDbContext db,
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
                        set.SetProperty(row => row.State, SmsStates.Unknown)
                            .SetProperty(row => row.Reason, "no_answer")
                            .SetProperty(row => row.UpdatedUtc, now),
                    ct
                );
        }
        await transaction.CommitAsync(ct);
    }
}
