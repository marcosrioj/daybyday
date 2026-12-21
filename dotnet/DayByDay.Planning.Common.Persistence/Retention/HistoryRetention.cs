using DayByDay.Planning.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace DayByDay.Planning.Common.Persistence.Retention;

// Removes record history once it is older than the retention window. A history step keeps the text a record held
// before and after a change, which an undo needs and which makes a database or backup copy sensitive, so the window
// bounds how long overwritten text is kept. The sweep follows the first save that happens after the interval, because
// the application has no background worker, and it never fails the save that triggered it.
public sealed class HistoryRetention(TimeProvider clock, ILogger<HistoryRetention> logger)
    : SaveChangesInterceptor
{
    // An undo reaches back this far. An operation older than this can no longer be undone.
    public static readonly TimeSpan Window = TimeSpan.FromDays(180);

    // At most one sweep an hour. A sweep is one indexed delete, so a smaller interval would only repeat it.
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private long lastTicks = long.MinValue;

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default
    )
    {
        if (eventData.Context is PlanningDbContext db)
        {
            await Sweep(db, cancellationToken);
        }
        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (eventData.Context is PlanningDbContext db)
        {
            Sweep(db, CancellationToken.None).GetAwaiter().GetResult();
        }
        return result;
    }

    private async Task Sweep(PlanningDbContext db, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var previous = Interlocked.Read(ref lastTicks);
        if (previous != long.MinValue && now.UtcTicks >= previous && now.UtcTicks - previous < Interval.Ticks)
        {
            return;
        }
        // Claim the interval first so that concurrent saves do not sweep together. A failed sweep gives it back.
        if (Interlocked.CompareExchange(ref lastTicks, now.UtcTicks, previous) != previous)
        {
            return;
        }
        try
        {
            await Expire(db, now, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Interlocked.Exchange(ref lastTicks, previous);
            logger.LogWarning("Record history retention could not run. {Reason}", exception.GetType().Name);
        }
    }

    // Deletes whole operations. A batch or an undo writes several steps, so a step is kept while any step of its
    // operation is still inside the window, which keeps the operation undoable as a whole.
    internal static Task<int> Expire(PlanningDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var cutoff = now - Window;
        return db
            .RecordVersions.Where(row =>
                row.CreatedUtc < cutoff
                && !db.RecordVersions.Any(other =>
                    other.OperationId == row.OperationId && other.CreatedUtc >= cutoff
                )
            )
            .ExecuteDeleteAsync(ct);
    }
}
