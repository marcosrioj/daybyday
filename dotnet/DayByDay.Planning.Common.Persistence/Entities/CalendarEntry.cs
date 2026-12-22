namespace DayByDay.Planning.Common.Persistence.Entities;

public sealed class CalendarEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; set; }
    public required string Title { get; set; }
    public required string Zone { get; set; }
    public bool Primary { get; set; }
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
}
