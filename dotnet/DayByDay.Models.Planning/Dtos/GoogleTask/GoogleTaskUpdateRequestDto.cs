using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Models.Planning.Dtos.GoogleTask;

public sealed record GoogleTaskUpdateRequestDto(
    string Etag,
    string ListId,
    string Title,
    string Description,
    DateOnly? DueDate,
    bool Completed,
    DateOnly? Deadline = null,
    bool ClearDeadline = false,
    int? Priority = null,
    int? EstimateMinutes = null,
    TaskReminderDto[]? Reminders = null,
    string? Recurrence = null
);
