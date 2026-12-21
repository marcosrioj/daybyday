using DayByDay.Models.Planning.Dtos.Planner;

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
    GoogleTaskLinkDto[] Links,
    int Priority = 0,
    int? EstimateMinutes = null,
    TaskReminderDto[]? Reminders = null,
    int ItemsTotal = 0,
    int ItemsChecked = 0,
    int AttachmentCount = 0,
    string? Recurrence = null,
    string SyncState = "local_only",
    DateTimeOffset? LastSyncedUtc = null,
    DateTimeOffset? CreatedUtc = null
);
