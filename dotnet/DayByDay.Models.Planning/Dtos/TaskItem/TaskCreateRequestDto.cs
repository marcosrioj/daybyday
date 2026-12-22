using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Models.Planning.Dtos.TaskItem;

// Provider and ExternalId name what the task comes from, such as an email by its Message-ID. A second create with the
// same source answers the task that the first one made.
public sealed record TaskCreateRequestDto(
    string ListId,
    string Title,
    string Description,
    DateOnly? DueDate,
    bool Completed,
    string? ParentId = null,
    DateOnly? Deadline = null,
    int? Priority = null,
    int? EstimateMinutes = null,
    TaskReminderDto[]? Reminders = null,
    string? Recurrence = null,
    string? Provider = null,
    string? ExternalId = null
);
