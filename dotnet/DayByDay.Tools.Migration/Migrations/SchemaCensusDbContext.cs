using System.Globalization;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Tools.Migration.Migrations;

// Counts the rows of each user, and what was spent, before and after the tables of a module move. The same numbers have to
// come out. It reads two columns of each table and changes nothing.
internal sealed class SchemaCensusDbContext(DbContextOptions<SchemaCensusDbContext> options) : DbContext(options)
{
    public const string Former = "sms";
    public const string Present = "messages";

    private static readonly string[] Owned =
    [
        "assignments",
        "attempts",
        "consents",
        "conversations",
        "dispatches",
        "links",
        "messages",
        "participants",
        "phones",
        "receipts",
        "reminders",
        "transitions",
        "verifications",
    ];

    private static readonly string[] Shared = ["contacts", "counters", "installation", "lines", "suppressions"];

    private sealed class OwnedRow
    {
        public Guid? UserId { get; init; }
    }

    private sealed class SharedRow { }

    private sealed class CostRow
    {
        public required string Currency { get; init; }
        public long Units { get; init; }
        public long EstimatedMicros { get; init; }
        public long SettledMicros { get; init; }
        public long ActualMicros { get; init; }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        foreach (var schema in new[] { Former, Present })
        {
            foreach (var table in Owned)
            {
                modelBuilder.SharedTypeEntity<OwnedRow>(
                    $"{schema}.{table}",
                    row =>
                    {
                        row.HasNoKey().ToView(table, schema);
                        row.Property(item => item.UserId).HasColumnName("user_id");
                    }
                );
            }
            foreach (var table in Shared)
            {
                modelBuilder.SharedTypeEntity<SharedRow>(
                    $"{schema}.{table}",
                    row => row.HasNoKey().ToView(table, schema)
                );
            }
            modelBuilder.SharedTypeEntity<CostRow>(
                $"{schema}.usage",
                row =>
                {
                    row.HasNoKey().ToView("usage", schema);
                    row.Property(item => item.Currency).HasColumnName("currency");
                    row.Property(item => item.Units).HasColumnName("units");
                    row.Property(item => item.EstimatedMicros).HasColumnName("estimated_micros");
                    row.Property(item => item.SettledMicros).HasColumnName("settled_micros");
                    row.Property(item => item.ActualMicros).HasColumnName("actual_micros");
                }
            );
        }
    }

    // One line for each table and user, for each shared table and for each currency.
    public async Task<string[]> Count(string schema, CancellationToken ct)
    {
        var lines = new List<string>();
        foreach (var table in Owned)
        {
            var users = await Set<OwnedRow>($"{schema}.{table}")
                .GroupBy(row => row.UserId)
                .Select(group => new { group.Key, Rows = group.Count() })
                .ToListAsync(ct);
            lines.AddRange(users.Select(user => $"{table} {user.Key} {user.Rows}"));
        }
        foreach (var table in Shared)
        {
            lines.Add($"{table} {await Set<SharedRow>($"{schema}.{table}").CountAsync(ct)}");
        }
        var costs = await Set<CostRow>($"{schema}.usage")
            .GroupBy(row => row.Currency)
            .Select(group => new
            {
                group.Key,
                Units = group.Sum(row => row.Units),
                Estimated = group.Sum(row => row.EstimatedMicros),
                Settled = group.Sum(row => row.SettledMicros),
                Actual = group.Sum(row => row.ActualMicros),
            })
            .ToListAsync(ct);
        lines.AddRange(
            costs.Select(cost =>
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"usage {cost.Key} {cost.Units} {cost.Estimated} {cost.Settled} {cost.Actual}"
                )
            )
        );
        lines.Sort(StringComparer.Ordinal);
        return [.. lines];
    }
}
