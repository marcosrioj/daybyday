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

    // Where the record came from, such as an email by its Message-ID. Once a provider holds a copy, both name that copy and
    // the etag is set. A record without an etag has no copy, and one whose copy was deleted there still names it.
    public string? Provider { get; set; }
    public string? ExternalId { get; set; }
    public string? ExternalEtag { get; set; }
    public required string SyncState { get; set; }
    public DateTimeOffset? LastSyncedUtc { get; set; }

    // True when the last push sent a shortened description because the provider keeps less text. The full text stays here.
    public bool PushTruncated { get; set; }
}
