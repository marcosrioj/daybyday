using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// A member's tasks and events are counted under a lock of their own, held from the count until the new row is saved, so
// simultaneous requests of the same member can never take the count past the limit (as questions already work). Two
// members never wait for each other. The owner is never limited and pays neither a transaction nor a lock.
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
        if (!limited || UserRoles.IsOwner(user))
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
