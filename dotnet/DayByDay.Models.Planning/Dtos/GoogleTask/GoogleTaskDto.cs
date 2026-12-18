namespace DayByDay.Models.Planning.Dtos.GoogleTask;

public sealed record GoogleTaskDto(
    string Id,
    string Etag,
    string ListId,
    string Title,
    string Description,
    DateOnly? DueDate,
    bool Completed,
    bool ReadOnly,
    string? ParentId,
    DateOnly? Deadline,
    string? WebLink,
    DateTimeOffset? UpdatedUtc,
    DateTimeOffset? CompletedUtc,
    GoogleTaskLinkDto[] Links
);
