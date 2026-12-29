using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DayByDay.Sms.Business.Message.Persistence;

// Counts of what was used, for costs and for limits. Each change is one statement of the database, so two workers never
// lose each other's. A row that does not exist yet is added first.
internal sealed class SmsLedger(IDbContextFactory<SmsDbContext> factory)
{
    // Messages of one user and to one phone in a day.
    public const string PerUser = "sent_user";
    public const string PerRecipient = "sent_recipient";
    public static readonly TimeSpan Day = TimeSpan.FromDays(1);

    // Adds to the estimate of a day. A negative amount takes back what was reserved for a message that was not sent.
    public async Task Estimate(
        DateOnly day,
        string provider,
        string category,
        string currency,
        long units,
        long micros,
        CancellationToken ct
    )
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await Prepare(db, day, provider, category, currency, ct);
        await Rows(db, day, provider, category, currency)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Units, row => row.Units + units)
                        .SetProperty(row => row.EstimatedMicros, row => row.EstimatedMicros + micros),
                ct
            );
    }

    // Puts the provider's price in the place of an estimate.
    public async Task Settle(
        DateOnly day,
        string provider,
        string category,
        string currency,
        long estimate,
        long actual,
        CancellationToken ct
    )
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await Prepare(db, day, provider, category, currency, ct);
        await Rows(db, day, provider, category, currency)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.SettledMicros, row => row.SettledMicros + estimate)
                        .SetProperty(row => row.ActualMicros, row => row.ActualMicros + actual),
                ct
            );
    }

    // What this month cost: the real prices, and the estimates that none replaced yet.
    public static Task<long> Spent(SmsDbContext db, string provider, DateOnly today, CancellationToken ct)
    {
        var from = new DateOnly(today.Year, today.Month, 1);
        var to = from.AddMonths(1);
        return db
            .Usage.Where(row => row.Provider == provider && row.Day >= from && row.Day < to)
            .SumAsync(row => row.EstimatedMicros - row.SettledMicros + row.ActualMicros, ct);
    }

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
        SmsDbContext db,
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

    private static IQueryable<UsageEntry> Rows(
        SmsDbContext db,
        DateOnly day,
        string provider,
        string category,
        string currency
    ) =>
        db.Usage.Where(row =>
            row.Day == day && row.Provider == provider && row.Category == category && row.Currency == currency
        );

    private static async Task Prepare(
        SmsDbContext db,
        DateOnly day,
        string provider,
        string category,
        string currency,
        CancellationToken ct
    )
    {
        if (await Rows(db, day, provider, category, currency).AnyAsync(ct))
        {
            return;
        }
        db.Usage.Add(
            new()
            {
                Day = day,
                Provider = provider,
                Category = category,
                Currency = currency,
            }
        );
        await Added(db, ct);
    }

    // False when another worker added the same row first.
    private static async Task<bool> Added(SmsDbContext db, CancellationToken ct)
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

    public static (long Outbound, long Carrier) Parts(int segments, CostRules.Prices prices) =>
        (segments * prices.Outbound, segments * prices.Carrier);
}
