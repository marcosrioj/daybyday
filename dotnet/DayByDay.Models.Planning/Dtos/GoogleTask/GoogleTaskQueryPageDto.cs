namespace DayByDay.Models.Planning.Dtos.GoogleTask;

// Tasks holds GoogleTaskDto items for fields=full and GoogleTaskSummaryDto items for fields=summary.
public sealed record GoogleTaskQueryPageDto(
    bool Connected,
    GoogleTaskListDto[] Lists,
    object[] Tasks,
    bool HasMore,
    int Total = 0
);
