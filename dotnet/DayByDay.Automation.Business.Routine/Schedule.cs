namespace DayByDay.Automation;

public record Schedule(Guid Id, int Version, string Kind, byte[] Name, string Cron, string Zone, bool Paused, DateTimeOffset NextUtc);
