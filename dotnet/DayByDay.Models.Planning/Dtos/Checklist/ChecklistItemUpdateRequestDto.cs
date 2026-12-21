namespace DayByDay.Models.Planning.Dtos.Checklist;

// Absent or null fields stay as they are. An item's text cannot be empty.
public sealed record ChecklistItemUpdateRequestDto(
    string? Text = null,
    bool? Checked = null,
    int? Position = null
);
