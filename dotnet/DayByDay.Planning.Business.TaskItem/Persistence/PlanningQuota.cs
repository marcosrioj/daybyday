using DayByDay.Planning.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// A user's tasks and events are counted under a lock of their own, held from the count until the new row is saved, so
// simultaneous requests of the same user can never take the count past the limit. Two users never wait for each other.
internal static class PlanningQuota
{
    internal const long Lock = 7443005;

    // Returns the open transaction to commit after the save, or null when nothing is limited.
    public static async Task<IDbContextTransaction?> Begin(
        PlanningDbContext db,
        Guid user,
        bool limited,
        CancellationToken ct
    )
    {
        if (!limited)
        {
            return null;
        }
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.AcquireLock(Lock, user, ct);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
        return transaction;
    }
}
