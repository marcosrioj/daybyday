namespace DayByDay.Models.Planning.Dtos.Checklist;

// What an upsert did to each submitted item, and the checklist and the etag of the task after it.
public sealed record ChecklistUpsertResultDto(
    int Created,
    int Updated,
    int Unchanged,
    int ItemsTotal,
    int ItemsChecked,
    string Etag,
    ChecklistItemResultDto[] Results
);
