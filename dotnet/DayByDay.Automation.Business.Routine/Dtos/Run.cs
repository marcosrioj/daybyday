namespace DayByDay.Automation;

public record Run(Guid Id, Guid RoutineId, DateTimeOffset ScheduledUtc, DateTimeOffset? FinishedUtc, string Status, string Summary);
