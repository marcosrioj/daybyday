using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Models.Planning.Dtos.Calendar;

public sealed record CalendarEventDto(
    string Id,
    string Etag,
    string Title,
    string Description,
    DateOnly? DueDate,
    DateOnly? EndDate,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    bool Recurring,
    bool ReadOnly,
    string Location,
    string? Zone,
    string Visibility,
    string Transparency,
    string? ColorId,
    string ReminderMode,
    CalendarReminderDto[] Reminders,
    string? SeriesId,
    string? WebLink,
    string? MeetingLink,
    int AttendeeCount,
    bool Completed = false,
    CalendarAttendeeDto[]? Attendees = null,
    int AttachmentCount = 0,
    string? Recurrence = null,
    string SyncState = "local_only",
    DateTimeOffset? LastSyncedUtc = null,
    string? CalendarId = null
);
