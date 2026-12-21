namespace DayByDay.Models.Planning.Dtos.Calendar;

// A calendar record Google reports as changed after a given instant. A series appears once, as its first record.
public sealed record CalendarChangeDto(
    string Id,
    string Title,
    bool Deleted,
    DateTimeOffset? CreatedUtc,
    DateTimeOffset UpdatedUtc
);
