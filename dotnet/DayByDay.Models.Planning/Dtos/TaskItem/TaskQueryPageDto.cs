namespace DayByDay.Models.Planning.Dtos.TaskItem;

// Tasks holds TaskDto items for fields=full and TaskSummaryDto items for fields=summary.
public sealed record TaskQueryPageDto(TaskListDto[] Lists, object[] Tasks, bool HasMore, int Total = 0);
