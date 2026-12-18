namespace DayByDay.Automation;

public record Routine(Guid Id, int Version, string Kind, string Name, string Cron, string Zone, bool Paused, DateTimeOffset[] NextUtc);
