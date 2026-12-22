namespace DayByDay.Planning.Common.Persistence.Entities;

// Retry bookkeeping for one record that waits to be pushed to a provider, or the two versions of a record that changed
// on both sides. The record's own sync_state says that it waits. This row says when to try again and why it failed.
public sealed class SyncQueueEntry
{
    public const string Queued = "queued";
    public const string Conflict = "conflict";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string Provider { get; set; }
    public required string Kind { get; init; }
    public Guid RecordId { get; init; }
    public required string State { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptUtc { get; set; }

    // A short error code, never provider text, so no record content reaches the log or a backup.
    public string? LastError { get; set; }

    // The provider's version of a conflicted record when it was found. Local edits stay in the record itself.
    public string? RemoteJson { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
