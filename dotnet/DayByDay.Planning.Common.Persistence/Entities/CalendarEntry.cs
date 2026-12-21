namespace DayByDay.Planning.Common.Persistence.Entities;

public sealed class CalendarEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string Title { get; set; }
    public required string Zone { get; set; }
    public bool Primary { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
    public DateTimeOffset? DeletedUtc { get; set; }
    public string? GoogleId { get; set; }
    public string? GoogleEtag { get; set; }
    public required string SyncState { get; set; }
    public DateTimeOffset? LastSyncedUtc { get; set; }
}
