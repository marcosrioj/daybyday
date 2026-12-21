namespace DayByDay.Models.Planning.Dtos.Overview;

public sealed record TodayTaskDto(
    string Id,
    string ListId,
    string Etag,
    string Title,
    DateOnly? DueDate,
    DateOnly? Deadline
);
