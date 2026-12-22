using DayByDay.Planning.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

internal static class SyncLinks
{
    // Turns every record linked to a provider into a local one and forgets what the sync kept about the provider. The
    // records stay, and one that was read-only because of its source becomes an ordinary record. The caller owns the
    // transaction.
    public static async Task Remove(PlanningDbContext db, Guid userId, string provider, CancellationToken ct)
    {
        await db
            .TaskLists.Where(row => row.UserId == userId && row.Provider == provider)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Provider, (string?)null)
                        .SetProperty(row => row.ExternalId, (string?)null)
                        .SetProperty(row => row.ExternalEtag, (string?)null)
                        .SetProperty(row => row.SyncState, SyncStates.LocalOnly),
                ct
            );
        await db
            .Calendars.Where(row => row.UserId == userId && row.Provider == provider)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Provider, (string?)null)
                        .SetProperty(row => row.ExternalId, (string?)null)
                        .SetProperty(row => row.ExternalEtag, (string?)null)
                        .SetProperty(row => row.SyncState, SyncStates.LocalOnly),
                ct
            );
        await db
            .Tasks.Where(row => row.UserId == userId && row.Provider == provider)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Provider, (string?)null)
                        .SetProperty(row => row.ExternalId, (string?)null)
                        .SetProperty(row => row.ExternalEtag, (string?)null)
                        .SetProperty(row => row.ReadOnly, false)
                        .SetProperty(row => row.PushTruncated, false)
                        .SetProperty(row => row.SyncState, SyncStates.LocalOnly),
                ct
            );
        await db
            .Events.Where(row => row.UserId == userId && row.Provider == provider)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Provider, (string?)null)
                        .SetProperty(row => row.ExternalId, (string?)null)
                        .SetProperty(row => row.ExternalEtag, (string?)null)
                        .SetProperty(row => row.ReadOnly, false)
                        .SetProperty(row => row.PushTruncated, false)
                        .SetProperty(row => row.SyncState, SyncStates.LocalOnly),
                ct
            );
        await db
            .SyncQueue.Where(row => row.UserId == userId && row.Provider == provider)
            .ExecuteDeleteAsync(ct);
        await db
            .SyncChannels.Where(row => row.UserId == userId && row.Provider == provider)
            .ExecuteDeleteAsync(ct);
        await db
            .SyncCursors.Where(row => row.UserId == userId && row.Provider == provider)
            .ExecuteDeleteAsync(ct);
    }
}
