using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Admin;

// The value of each variable: what the owner saved in Admin, else the environment variable of the same name, else the
// built-in default. The saved values are read in one small query and kept for a few seconds, so a request never waits
// for the database to learn a limit. A change the owner saves is visible at once in this process. When the database
// cannot be read the last values stay in force, and the first read falls back to the environment, so a restore or an
// outage never stops a request that only needed a limit.
public sealed class DatabaseVariables(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    Func<string, string?>? environment = null
) : IVariables
{
    public static readonly TimeSpan Fresh = TimeSpan.FromSeconds(5);

    private readonly EnvironmentVariables seed = new(environment);
    private readonly object gate = new();
    private Snapshot? snapshot;

    public string Get(string name) => Resolve(name).Value;

    public string Source(string name) => Resolve(name).Source;

    // The saved values and when each was saved, read now. Admin lists these.
    public IReadOnlyDictionary<string, DateTimeOffset> Saved()
    {
        var current = Load();
        return current.Updated;
    }

    // Forget what was read, so the next request sees what was just saved or removed.
    public void Invalidate()
    {
        lock (gate)
        {
            snapshot = null;
        }
    }

    private (string Value, string Source) Resolve(string name)
    {
        var definition = Variables.Find(name)
            ?? throw new ArgumentException("Unknown variable.", nameof(name));
        if (Load().Values.TryGetValue(name, out var saved) && definition.Normalize(saved) is { } value)
        {
            return (value, "database");
        }
        return (seed.Get(name), seed.Source(name));
    }

    private Snapshot Load()
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (snapshot is { } current && now - current.ReadUtc < Fresh)
            {
                return current;
            }
            try
            {
                using var db = factory.CreateDbContext();
                var rows = db
                    .Variables.AsNoTracking()
                    .Select(row => new
                    {
                        row.Name,
                        row.Value,
                        row.UpdatedUtc,
                    })
                    .ToList();
                snapshot = new Snapshot(
                    now,
                    rows.ToDictionary(row => row.Name, row => row.Value, StringComparer.Ordinal),
                    rows.ToDictionary(row => row.Name, row => row.UpdatedUtc, StringComparer.Ordinal)
                );
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // Keep the last values, and try again after the freshness window.
                snapshot = snapshot is { } last
                    ? last with
                    {
                        ReadUtc = now,
                    }
                    : new Snapshot(
                        now,
                        new Dictionary<string, string>(),
                        new Dictionary<string, DateTimeOffset>()
                    );
            }
            return snapshot;
        }
    }

    private sealed record Snapshot(
        DateTimeOffset ReadUtc,
        IReadOnlyDictionary<string, string> Values,
        IReadOnlyDictionary<string, DateTimeOffset> Updated
    );
}
