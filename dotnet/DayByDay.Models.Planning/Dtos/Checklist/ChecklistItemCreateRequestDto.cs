namespace DayByDay.Models.Planning.Dtos.Checklist;

// Key is an optional natural key unique inside the task, used by task_items_batch_upsert.
public sealed record ChecklistItemCreateRequestDto(
    string Text,
    string? Key = null,
    bool Checked = false,
    int? Position = null
);
