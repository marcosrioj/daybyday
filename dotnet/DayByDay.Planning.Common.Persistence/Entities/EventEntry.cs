namespace DayByDay.Planning.Common.Persistence.Entities;

// One event, a recurring series (RecurrenceRule set) or one exception of a series (SeriesId set).
// A timed event uses StartUtc and EndUtc. An all-day event uses StartDate and an exclusive EndDate.
public sealed class EventEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid CalendarId { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public required string Location { get; set; }
    public DateTimeOffset? StartUtc { get; set; }
    public DateTimeOffset? EndUtc { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string? Zone { get; set; }
    public string? RecurrenceRule { get; set; }
    public Guid? SeriesId { get; set; }
    public DateTimeOffset? OriginalStartUtc { get; set; }
    public DateOnly? OriginalStartDate { get; set; }
    public bool Cancelled { get; set; }
    public required string Visibility { get; set; }
    public required string Transparency { get; set; }
    public string? ColorId { get; set; }
    public required string ReminderMode { get; set; }
    public required string RemindersJson { get; set; }
    public required string AttendeesJson { get; set; }
    public string? MeetingLink { get; set; }
    public string? WebLink { get; set; }
    public bool Completed { get; set; }
    public bool ReadOnly { get; set; }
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
