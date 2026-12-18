namespace DayByDay.Models.Automation.Dtos.Routine;

public sealed record RoutineDto(
    Guid Id,
    int Version,
    string Kind,
    string Name,
    string Cron,
    string Zone,
    bool Paused,
    DateTimeOffset[] NextUtc
);
