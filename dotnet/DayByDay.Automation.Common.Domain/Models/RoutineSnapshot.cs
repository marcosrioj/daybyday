namespace DayByDay.Automation.Common.Domain.Models;

// The encrypted snapshot always restores a paused routine, without pending occurrences.
public sealed record RoutineSnapshot(
    Guid Id,
    int Version,
    string Kind,
    string Name,
    string Cron,
    string Zone,
    bool Paused,
    DateTimeOffset[] NextUtc
);
