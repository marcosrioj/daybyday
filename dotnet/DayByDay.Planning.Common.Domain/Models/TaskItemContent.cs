namespace DayByDay.Planning.Common.Domain.Models;

public sealed record TaskItemContent(
    Guid Id,
    string Title,
    string Description = "",
    string ListName = "",
    string Tags = "",
    int Priority = 0,
    DateOnly? DueDate = null,
    DateTimeOffset? StartUtc = null,
    DateTimeOffset? EndUtc = null,
    string Kind = "task",
    string Recurrence = "none",
    bool Completed = false,
    bool Archived = false,
    int Version = 0
);
