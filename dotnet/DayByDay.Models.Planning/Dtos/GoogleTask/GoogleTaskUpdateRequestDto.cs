namespace DayByDay.Models.Planning.Dtos.GoogleTask;

public sealed record GoogleTaskUpdateRequestDto(
    string Etag,
    string ListId,
    string Title,
    string Description,
    DateOnly? DueDate,
    bool Completed,
    DateOnly? Deadline = null,
    bool ClearDeadline = false
);
