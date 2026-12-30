namespace DayByDay.Messages.Common.Persistence.Entities;

// How often something happened in one window of time, for a limit. Subject is a digest, so the row names nobody.
public sealed class CounterEntry
{
    public required string Kind { get; init; }
    public required string Subject { get; init; }
    public DateTimeOffset WindowUtc { get; init; }
    public int Count { get; set; }
    public DateTimeOffset ExpiresUtc { get; init; }
}
