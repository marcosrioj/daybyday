namespace DayByDay.Automation;

internal record Ticket(Guid RoutineId, int Version, string Kind, string Zone, DateTimeOffset At, bool Simulate, bool Late);
