using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleTask;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// Validates and applies the optional tasks_list filters. Every filter narrows the result (AND).
internal static class GoogleTaskFilter
{
    public static bool Summary(GoogleTaskQueryDto query) => query.Fields == "summary";

    public static string? Search(GoogleTaskQueryDto query) =>
        string.IsNullOrWhiteSpace(query.Search) ? null : PlanningText.Fold(query.Search.Trim());

    public static void Validate(GoogleTaskQueryDto query)
    {
        if (query.Offset < 0 || query.Limit is < 1 or > 100)
        {
            throw new ApiErrorException("invalid_page") { Details = Field("limit") };
        }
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

    public static IEnumerable<GoogleTaskDto> Apply(IEnumerable<GoogleTaskDto> tasks, GoogleTaskQueryDto query)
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

    public static GoogleTaskSummaryDto ToSummary(GoogleTaskDto task) =>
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
        new("invalid_filter")
        {
            Details = new Dictionary<string, object?> { ["field"] = field, ["reason"] = reason },
        };

    private static Dictionary<string, object?> Field(string name) => new() { ["field"] = name };
}
