namespace DayByDay.Models.Planning.Dtos.Checklist;

// Created, updated or unchanged, per submitted item and in the same order.
public sealed record ChecklistItemResultDto(int Index, string Key, string Outcome, ChecklistItemDto Item);
