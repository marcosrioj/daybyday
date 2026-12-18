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
    string Recurrence = "none"
);
