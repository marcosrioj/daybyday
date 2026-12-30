using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DayByDay.Messages.Business.Conversation.Sms.Persistence;

// What text messages cost, next to the counts of the limits. Each change is one statement of the database, so two workers
// never lose each other's. A row that does not exist yet is added first.
internal sealed class SmsLedger(IDbContextFactory<MessagesDbContext> factory) : MessageCounters(factory)
{
    private readonly IDbContextFactory<MessagesDbContext> factory = factory;

    // Messages of one user and to one phone in a day.
    public const string PerUser = "sent_user";
    public const string PerRecipient = "sent_recipient";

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
    public static Task<long> Spent(
        MessagesDbContext db,
        string provider,
        DateOnly today,
        CancellationToken ct
    )
    {
        var from = new DateOnly(today.Year, today.Month, 1);
        var to = from.AddMonths(1);
        return db
            .Usage.Where(row => row.Provider == provider && row.Day >= from && row.Day < to)
            .SumAsync(row => row.EstimatedMicros - row.SettledMicros + row.ActualMicros, ct);
    }

    private static IQueryable<UsageEntry> Rows(
        MessagesDbContext db,
        DateOnly day,
        string provider,
        string category,
        string currency
    ) =>
        db.Usage.Where(row =>
            row.Day == day && row.Provider == provider && row.Category == category && row.Currency == currency
        );

    private static async Task Prepare(
        MessagesDbContext db,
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

    public static (long Outbound, long Carrier) Parts(int segments, CostRules.Prices prices) =>
        (segments * prices.Outbound, segments * prices.Carrier);
}
