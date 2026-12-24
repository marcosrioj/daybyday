using Microsoft.EntityFrameworkCore;

namespace DayByDay.Common.EntityFramework.Core.DbContext;

// Changes every row of a query. The rows are read and saved in parts, so a long table is never held in memory, and the
// transaction of the caller makes all of it one change.
public static class RowRewriter
{
    private const int Part = 256;
    private const string Id = "Id";

    public static async Task Rewrite<T>(
        this ModuleDbContext db,
        IQueryable<T> rows,
        Action<T> change,
        CancellationToken ct
    )
        where T : class
    {
        var ids = await rows.AsNoTracking().Select(row => EF.Property<Guid>(row, Id)).ToArrayAsync(ct);
        foreach (var part in ids.Chunk(Part))
        {
            foreach (
                var row in await rows.Where(row => part.Contains(EF.Property<Guid>(row, Id))).ToArrayAsync(ct)
            )
            {
                change(row);
            }
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }
}
