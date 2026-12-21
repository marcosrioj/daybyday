namespace DayByDay.Models.Planning.Dtos.Overview;

public sealed record TodayEventDto(
    string Id,
    string Title,
    bool AllDay,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    DateOnly? DueDate,
    DateOnly? EndDate,
    string Location
);
