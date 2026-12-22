using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.TaskItem;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// Validates and applies the optional tasks_list filters. Every filter narrows the result (AND).
internal static class TaskFilter
{
    public static bool Summary(TaskQueryDto query) => query.Fields == "summary";

    public static string? Search(TaskQueryDto query) =>
        string.IsNullOrWhiteSpace(query.Search) ? null : PlanningText.Fold(query.Search.Trim());

    // The bounds of every list that is read in pages.
    public static void Page(int offset, int limit)
    {
        if (offset < 0)
        {
            throw ApiErrorException.Rejected("invalid_page", "offset", "Use 0 or more.");
        }
        if (limit is < 1 or > 100)
        {
            throw ApiErrorException.Rejected("invalid_page", "limit", "Use 1 to 100.");
        }
    }

    public static void Validate(TaskQueryDto query)
    {
        Page(query.Offset, query.Limit);
        if (query.Status is not (null or "open" or "completed" or "all"))
        {
            throw Invalid("status", "Use open, completed or all.");
        }
        if (query.Fields is not (null or "summary" or "full"))
        {
            throw Invalid("fields", "Use summary or full.");
        }
        if (query.DueFrom > query.DueTo)
        {
            throw Invalid("dueFrom", "dueFrom must not be after dueTo.");
        }
        if (query.DeadlineFrom > query.DeadlineTo)
        {
            throw Invalid("deadlineFrom", "deadlineFrom must not be after deadlineTo.");
        }
        if (query.Search is { Length: > PlanningText.MaxSearch })
        {
            throw Invalid("search", $"Use at most {PlanningText.MaxSearch} characters.");
        }
    }

    public static IEnumerable<TaskDto> Apply(IEnumerable<TaskDto> tasks, TaskQueryDto query)
    {
        var search = Search(query);
        return tasks.Where(task =>
            (query.ListId == null || task.ListId == query.ListId)
            && (query.Status is null or "all" || task.Completed == (query.Status == "completed"))
            && InRange(task.DueDate, query.DueFrom, query.DueTo)
            && InRange(task.Deadline, query.DeadlineFrom, query.DeadlineTo)
            && (search == null || PlanningText.Matches(search, task.Title, task.Description))
        );
    }

    public static TaskSummaryDto ToSummary(TaskDto task) =>
        new(
            task.Id,
            task.ListId,
            task.Etag,
            task.Title,
            task.DueDate,
            task.Deadline,
            task.Completed,
            PlanningText.Excerpt(task.Description),
            task.Priority,
            task.ItemsTotal,
            task.ItemsChecked,
            task.SyncState
        );

    // A task without the date cannot satisfy a bound on it.
    private static bool InRange(DateOnly? value, DateOnly? from, DateOnly? to) =>
        (from == null && to == null)
        || (value != null && value >= (from ?? DateOnly.MinValue) && value <= (to ?? DateOnly.MaxValue));

    internal static ApiErrorException Invalid(string field, string reason) =>
        ApiErrorException.Rejected("invalid_filter", field, reason);
}
