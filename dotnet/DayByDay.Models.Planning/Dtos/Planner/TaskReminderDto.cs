namespace DayByDay.Models.Planning.Dtos.Planner;

// A task reminder at one exact instant. A task keeps at most 10.
public sealed record TaskReminderDto(DateTimeOffset AtUtc);
