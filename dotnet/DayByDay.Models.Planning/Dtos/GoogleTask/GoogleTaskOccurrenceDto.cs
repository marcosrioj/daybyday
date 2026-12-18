namespace DayByDay.Models.Planning.Dtos.GoogleTask;

public sealed record GoogleTaskOccurrenceDto(
    string Id,
    string Title,
    DateOnly ScheduledDate,
    bool Completed,
    string? Recurrence,
    string? WebLink,
    DateTimeOffset? UpdatedUtc,
    bool ReadOnly,
    DateOnly? NextDate = null,
    bool CountLimited = false
);
