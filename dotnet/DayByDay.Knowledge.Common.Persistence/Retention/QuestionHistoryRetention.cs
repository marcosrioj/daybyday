using DayByDay.Knowledge.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace DayByDay.Knowledge.Common.Persistence.Retention;

// Removes a member's question history once it is older than the retention window. A history step keeps the text a
// question held before and after a change, which an undo needs and which makes a database or backup copy sensitive,
// so the window bounds how long overwritten text of other people is kept. The owner's history is never trimmed:
// it is the owner's own knowledge base and keeping it is their decision.
//
// It follows the model of the Planning history retention. The sweep follows the first save that happens after the
// interval, because the application has no background worker, and it never fails the save that triggered it. It
// sees every member's rows, whoever the context is scoped to, so a quiet member is trimmed by a busy one's save.
// The questions themselves are never touched.
public sealed class QuestionHistoryRetention(
    TimeProvider clock,
    ILogger<QuestionHistoryRetention> logger,
    Guid owner
) : SaveChangesInterceptor
{
    // An undo of a member's question change reaches back this far. An operation older than this cannot be undone.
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
        if (eventData.Context is KnowledgeDbContext db)
        {
            await Sweep(db, cancellationToken);
        }
        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (eventData.Context is KnowledgeDbContext db)
        {
            Sweep(db, CancellationToken.None).GetAwaiter().GetResult();
        }
        return result;
    }

    private async Task Sweep(KnowledgeDbContext db, CancellationToken ct)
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
            await Expire(db, now, owner, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Interlocked.Exchange(ref lastTicks, previous);
            // Only the exception type: the message of a database error can quote a question.
            logger.LogWarning("Question history retention could not run. {Reason}", exception.GetType().Name);
        }
    }

    // Deletes whole operations of members. A batch or an undo writes several steps, so a step is kept while any step
    // of its operation is still inside the window, which keeps the operation undoable as a whole. The context's
    // own user filter is lifted on both sides of the comparison, because a sweep covers every member.
    internal static Task<int> Expire(
        KnowledgeDbContext db,
        DateTimeOffset now,
        Guid owner,
        CancellationToken ct
    )
    {
        var cutoff = now - Window;
        return db
            .QuestionVersions.IgnoreQueryFilters()
            .Where(row =>
                row.UserId != owner
                && row.CreatedUtc < cutoff
                && !db
                    .QuestionVersions.IgnoreQueryFilters()
                    .Any(other => other.OperationId == row.OperationId && other.CreatedUtc >= cutoff)
            )
            .ExecuteDeleteAsync(ct);
    }
}
