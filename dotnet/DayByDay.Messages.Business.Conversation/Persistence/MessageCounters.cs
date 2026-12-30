using DayByDay.Messages.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// Counts for limits. Each change is one statement of the database, so two workers never lose each other's.
internal class MessageCounters(IDbContextFactory<MessagesDbContext> factory)
{
    public static readonly TimeSpan Day = TimeSpan.FromDays(1);

    // Counts once more and says whether the limit still allowed it. Nothing is counted when it did not.
    public async Task<bool> Take(
        string kind,
        string subject,
        TimeSpan window,
        int limit,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var start = Window(now, window);
        await using var db = await factory.CreateDbContextAsync(ct);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var rows = db.Counters.Where(row =>
                row.Kind == kind && row.Subject == subject && row.WindowUtc == start
            );
            if (
                await rows.Where(row => row.Count < limit)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.Count, row => row.Count + 1), ct)
                == 1
            )
            {
                return true;
            }
            // A row that is not full was added by another request a moment ago. Then the next attempt counts on it.
            if (limit < 1 || await rows.AnyAsync(row => row.Count >= limit, ct))
            {
                return false;
            }
            db.Counters.Add(
                new()
                {
                    Kind = kind,
                    Subject = subject,
                    WindowUtc = start,
                    Count = 1,
                    ExpiresUtc = start + window,
                }
            );
            if (await Added(db, ct))
            {
                return true;
            }
        }
        return false;
    }

    public static Task<int> Count(
        MessagesDbContext db,
        string kind,
        string subject,
        TimeSpan window,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var start = Window(now, window);
        return db
            .Counters.Where(row => row.Kind == kind && row.Subject == subject && row.WindowUtc == start)
            .Select(row => row.Count)
            .SingleOrDefaultAsync(ct);
    }

    public static DateTimeOffset Window(DateTimeOffset now, TimeSpan window) =>
        new(now.UtcTicks - now.UtcTicks % window.Ticks, TimeSpan.Zero);

    // False when another worker added the same row first.
    protected static async Task<bool> Added(MessagesDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException error)
            when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }
}
