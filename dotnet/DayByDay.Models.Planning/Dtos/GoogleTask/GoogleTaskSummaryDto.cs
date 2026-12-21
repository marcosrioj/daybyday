namespace DayByDay.Models.Planning.Dtos.GoogleTask;

public sealed record GoogleTaskSummaryDto(
    string Id,
    string ListId,
    string Etag,
    string Title,
    DateOnly? DueDate,
    DateOnly? Deadline,
    bool Completed,
    string DescriptionExcerpt,
    int Priority = 0,
    int ItemsTotal = 0,
    int ItemsChecked = 0,
    string SyncState = "local_only"
);
