namespace DayByDay.Models.Planning.Dtos.Checklist;

public sealed record ChecklistDto(
    string TaskId,
    string Etag,
    int ItemsTotal,
    int ItemsChecked,
    ChecklistItemDto[] Items
);
