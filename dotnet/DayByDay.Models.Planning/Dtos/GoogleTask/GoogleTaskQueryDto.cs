namespace DayByDay.Models.Planning.Dtos.GoogleTask;

public sealed record GoogleTaskQueryDto(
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
