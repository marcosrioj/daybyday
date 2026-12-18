namespace DayByDay.Models.Planning.Dtos.GoogleTask;

public sealed record GoogleTaskCreateRequestDto(
    string ListId,
    string Title,
    string Description,
    DateOnly? DueDate,
    bool Completed,
    string? ParentId = null,
    DateOnly? Deadline = null
);
