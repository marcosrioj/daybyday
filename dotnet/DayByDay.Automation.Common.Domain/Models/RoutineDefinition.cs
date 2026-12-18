namespace DayByDay.Automation.Common.Domain.Models;

public sealed record RoutineDefinition(
    Guid Id,
    int Version,
    string Kind,
    string Name,
    string Cron,
    string Zone,
    bool Paused,
    DateTimeOffset NextUtc
);
