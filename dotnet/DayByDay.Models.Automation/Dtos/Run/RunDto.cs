namespace DayByDay.Models.Automation.Dtos.Run;

public sealed record RunDto(
    Guid Id,
    Guid RoutineId,
    DateTimeOffset ScheduledUtc,
    DateTimeOffset? FinishedUtc,
    string Status,
    string Summary
);
