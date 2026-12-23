using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// How many records a user holds, which an import reports before and after it.
internal static class PlanningCounts
{
    public static async Task<ImportCountsDto> Read(PlanningDbContext db, Guid userId, CancellationToken ct)
    {
        var tasks = db.Tasks.AsNoTracking().Where(row => row.UserId == userId && row.DeletedUtc == null);
        var events = db.Events.AsNoTracking().Where(row => row.UserId == userId && row.DeletedUtc == null);
        return new(
            await db.TaskLists.CountAsync(row => row.UserId == userId && row.DeletedUtc == null, ct),
            await tasks.CountAsync(ct),
            await tasks.CountAsync(row => row.ParentId != null, ct),
            await tasks.CountAsync(row => !row.Completed, ct),
            await events.CountAsync(row => row.SeriesId == null, ct),
            await events.CountAsync(row => row.RecurrenceRule != null, ct),
            await events.CountAsync(row => row.SeriesId != null, ct)
        );
    }
}
