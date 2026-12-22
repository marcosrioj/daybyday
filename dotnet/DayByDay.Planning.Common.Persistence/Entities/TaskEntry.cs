namespace DayByDay.Planning.Common.Persistence.Entities;

public sealed class TaskEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; set; }
    public Guid ListId { get; set; }
    public Guid? ParentId { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateOnly? Deadline { get; set; }
    public bool Completed { get; set; }
    public DateTimeOffset? CompletedUtc { get; set; }
    public long Position { get; set; }
    public short Priority { get; set; }
    public int? EstimateMinutes { get; set; }
    public required string RemindersJson { get; set; }
    public string? RecurrenceRule { get; set; }
    public bool ReadOnly { get; set; }
    public required string LinksJson { get; set; }
    public string? WebLink { get; set; }
    public required string Source { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
    public DateTimeOffset? DeletedUtc { get; set; }

    // The provider this record is linked to, with the ID and etag it has there. All null for a local record.
    public string? Provider { get; set; }
    public string? ExternalId { get; set; }
    public string? ExternalEtag { get; set; }
    public required string SyncState { get; set; }
    public DateTimeOffset? LastSyncedUtc { get; set; }

    // True when the last push sent a shortened description because the provider keeps less text. The full text stays here.
    public bool PushTruncated { get; set; }
}
