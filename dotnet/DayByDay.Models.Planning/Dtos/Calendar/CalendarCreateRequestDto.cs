using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Models.Planning.Dtos.Calendar;

// Provider and ExternalId name what the event comes from, such as an event of another calendar by its ID there. A second
// create with the same source answers the event that the first one made, and the event then has an ID of its own.
public sealed record CalendarCreateRequestDto(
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
    int? RecurrenceInterval = null,
    int? RecurrenceCount = null,
    DateOnly? RecurrenceUntil = null,
    string[]? RecurrenceDays = null,
    CalendarAttendeeDto[]? Attendees = null,
    string? MeetingLink = null,
    string? Provider = null,
    string? ExternalId = null
);
