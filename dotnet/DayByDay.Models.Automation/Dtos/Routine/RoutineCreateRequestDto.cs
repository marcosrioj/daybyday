namespace DayByDay.Models.Automation.Dtos.Routine;

public sealed record RoutineCreateRequestDto(
    Guid Id,
    int Version,
    string Kind,
    string Name,
    string Cron,
    string Zone,
    bool Paused,
    DateTimeOffset[] NextUtc
);
