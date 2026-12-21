using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Models.Planning.Dtos.Calendar;

public sealed record CalendarUpdateRequestDto(
    string Etag,
    string Id,
    string Title,
    string Description,
    string Zone,
    DateOnly? DueDate = null,
    DateOnly? EndDate = null,
    DateTimeOffset? StartUtc = null,
    DateTimeOffset? EndUtc = null,
    string Recurrence = "none",
    string? Location = null,
    string? Visibility = null,
    string? Transparency = null,
    string? ColorId = null,
    string? ReminderMode = null,
    CalendarReminderDto[]? Reminders = null,
    CalendarAttendeeDto[]? Attendees = null,
    string? MeetingLink = null
);
