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
    bool ReadOnly
);
