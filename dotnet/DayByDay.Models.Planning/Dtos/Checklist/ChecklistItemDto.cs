namespace DayByDay.Models.Planning.Dtos.Checklist;

public sealed record ChecklistItemDto(
    string Id,
    string TaskId,
    string? Key,
    string Text,
    bool Checked,
    DateTimeOffset? CheckedUtc,
    int Position
);
