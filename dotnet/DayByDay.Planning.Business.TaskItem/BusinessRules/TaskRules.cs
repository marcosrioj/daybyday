using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Common.Persistence.Entities;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// Limits and checks shared by every way of writing a task.
internal static class TaskRules
{
    // A provider may keep far less text than this. A local task still has a bound.
    public const int MaxDescription = 200_000;
    public const int MaxTitle = 1024;
    public const int MaxReminders = 10;
    public const int MaxEstimateMinutes = 60 * 24 * 30;
    public const int MaxItems = 500;
    public const int MaxItemText = 2000;

    public static string Title(string? title)
    {
        var text = title?.Trim() ?? "";
        if (text.Length == 0 || text.Length > MaxTitle)
        {
            throw Invalid("title", $"Use 1 to {MaxTitle} characters.");
        }
        return text;
    }

    public static string Description(string? description)
    {
        var text = description ?? "";
        if (text.Length > MaxDescription)
        {
            throw new ApiErrorException("description_too_long")
            {
                Details = new Dictionary<string, object?>
                {
                    ["field"] = "description",
                    ["limit"] = MaxDescription,
                    ["length"] = text.Length,
                },
            };
        }
        return text;
    }

    public static short Priority(int? priority)
    {
        if (priority is < 0 or > 3)
        {
            throw Invalid("priority", "Use 0 (none), 1 (low), 2 (medium) or 3 (high).");
        }
        return (short)(priority ?? 0);
    }

    public static int? Estimate(int? minutes)
    {
        if (minutes is < 0 or > MaxEstimateMinutes)
        {
            throw Invalid("estimateMinutes", $"Use 0 to {MaxEstimateMinutes} minutes.");
        }
        return minutes;
    }

    public static TaskReminderDto[] Reminders(TaskReminderDto[]? reminders)
    {
        if (reminders == null)
        {
            return [];
        }
        if (reminders.Length > MaxReminders)
        {
            throw Invalid("reminders", $"Use at most {MaxReminders} reminders.");
        }
        return reminders
            .Select(reminder => reminder ?? throw Invalid("reminders", "A reminder needs atUtc."))
            .Select(reminder => new TaskReminderDto(reminder.AtUtc.ToUniversalTime()))
            .DistinctBy(reminder => reminder.AtUtc)
            .OrderBy(reminder => reminder.AtUtc)
            .ToArray();
    }

    // The rule is stored as written after a strict parse. null means the task does not repeat.
    public static string? Recurrence(string? rule)
    {
        if (string.IsNullOrWhiteSpace(rule) || rule.Trim() == "none")
        {
            return null;
        }
        var parsed = RecurrenceRule.TryParse(rule)
            ?? throw Invalid("recurrence", "Use a daily, weekly, monthly or yearly RRULE.");
        _ = parsed;
        var text = rule.Trim();
        return text.StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase) ? text : "RRULE:" + text;
    }

    public static string ItemText(string? text)
    {
        var value = text?.Trim() ?? "";
        return value.Length is >= 1 and <= MaxItemText
            ? value
            : throw Invalid("text", $"Use 1 to {MaxItemText} characters.");
    }

    public static string? ItemKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }
        var value = key.Trim();
        return value.Length <= 200 && !value.Any(char.IsControl)
            ? value
            : throw Invalid("key", "Use a key of at most 200 printable characters.");
    }

    public static ApiErrorException TooManyItems() =>
        Invalid("items", $"A task holds at most {MaxItems} items.");

    // Checks the parent that a new or edited task names. self is the edited task.
    public static void Parent(TaskEntry parent, Guid listId, Guid? self)
    {
        if (parent.ListId != listId || parent.ParentId != null || parent.ReadOnly || parent.Id == self)
        {
            throw Invalid("parentId", "A subtask needs an editable top-level task in the same list.");
        }
    }

    public static void Repeats(string? rule, DateOnly? due, DateOnly? deadline, bool subtask)
    {
        if (rule != null && (subtask || due == null || deadline != null))
        {
            throw Invalid(
                "recurrence",
                "A repeating task needs a scheduled date, no deadline and no parent."
            );
        }
    }

    public static ApiErrorException Incomplete() =>
        Invalid("items", "An item is incomplete. Send every field that the tool names.");

    public static ApiErrorException Invalid(string field, string reason) =>
        ApiErrorException.Rejected("invalid_task", field, reason);
}
