using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// Limits and checks for creating, renaming and deleting a task list.
internal static class TaskListRules
{
    public const int MaxTitle = 200;
    public const int MaxLists = 100;

    public static string Title(string? title)
    {
        var text = title?.Trim() ?? "";
        if (text.Length == 0 || text.Length > MaxTitle || text.Any(char.IsControl))
        {
            throw Invalid("title", $"Use 1 to {MaxTitle} characters without control characters.");
        }
        return text;
    }

    public static ApiErrorException Taken() => Invalid("title", "Another list already has this name.");

    public static ApiErrorException Invalid(string field, string reason) =>
        ApiErrorException.Rejected("invalid_task_list", field, reason);
}
