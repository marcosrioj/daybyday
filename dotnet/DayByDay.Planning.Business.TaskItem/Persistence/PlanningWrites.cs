using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

internal static class PlanningWrites
{
    // Ends a write. A row that changed since it was read refuses it.
    public static async Task Save(PlanningDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw ApiErrorException.Conflict;
        }
    }
}
