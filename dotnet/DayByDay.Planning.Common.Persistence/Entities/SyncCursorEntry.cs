namespace DayByDay.Planning.Common.Persistence.Entities;

// What the sync remembers about one provider, by name. A backup carries only the account. The rest is rebuilt.
public sealed class SyncCursorEntry
{
    // The name of the mark that holds the provider account the linked records belong to.
    public const string Account = "account";

    public Guid UserId { get; init; }
    public required string Provider { get; init; }
    public required string Name { get; init; }
    public required string Value { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
