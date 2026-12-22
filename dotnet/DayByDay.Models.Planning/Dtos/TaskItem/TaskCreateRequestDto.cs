using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Models.Planning.Dtos.TaskItem;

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
    string? Recurrence = null
);
