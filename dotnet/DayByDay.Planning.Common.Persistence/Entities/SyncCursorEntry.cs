namespace DayByDay.Planning.Common.Persistence.Entities;

// Where the last pull from Google stopped, by name. A cursor is rebuilt after a restore, never archived.
public sealed class SyncCursorEntry
{
    public Guid UserId { get; init; }
    public required string Name { get; init; }
    public required string Value { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
