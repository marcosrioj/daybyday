namespace DayByDay.Models.Planning.Dtos.Checklist;

// Finds the item by Key. A new item starts with Checked. An existing item keeps the user's checked state.
public sealed record ChecklistItemUpsertDto(string Key, string Text, bool Checked = false);
