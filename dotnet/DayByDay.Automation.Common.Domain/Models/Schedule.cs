namespace DayByDay.Automation.Common.Domain.Models;

public sealed record Schedule(
    Guid Id,
    int Version,
    string Kind,
    byte[] Name,
    string Cron,
    string Zone,
    bool Paused,
    DateTimeOffset NextUtc
);
