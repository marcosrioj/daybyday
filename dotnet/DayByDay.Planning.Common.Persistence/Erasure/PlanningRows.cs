using DayByDay.Planning.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Common.Persistence.Erasure;

// Deletes every planning row one user owns. Both a backup restore and the removal of an account need the same list,
// so it lives here, next to the tables, where a new table is added and cannot be forgotten. The order follows the
// foreign keys: history and attachments first, then subtasks and series occurrences with their parents, then lists.
// The caller owns the transaction.
public static class PlanningRows
{
    public static async Task Clear(PlanningDbContext planning, Guid user, CancellationToken ct)
    {
        await planning.SyncQueue.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.SyncCursors.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.SyncChannels.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.RecordVersions.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.Attachments.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.TaskItems.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.Tasks.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.Events.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.Calendars.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.TaskLists.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
    }
}
