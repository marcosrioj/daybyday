namespace DayByDay.Planning.Common.Persistence.Entities;

public sealed class TaskEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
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
    public string? GoogleId { get; set; }
    public string? GoogleEtag { get; set; }
    public required string SyncState { get; set; }
    public DateTimeOffset? LastSyncedUtc { get; set; }

    // True when the last push sent a shortened description because Google keeps 8,192 characters. The full text stays here.
    public bool PushTruncated { get; set; }
}
