namespace DayByDay.Models.Planning.Dtos.TaskItem;

public sealed record TaskQueryDto(
    string? ListId = null,
    string? Status = null,
    DateOnly? DueFrom = null,
    DateOnly? DueTo = null,
    DateOnly? DeadlineFrom = null,
    DateOnly? DeadlineTo = null,
    string? Search = null,
    string? Fields = null,
    int Offset = 0,
    int Limit = 50
);
