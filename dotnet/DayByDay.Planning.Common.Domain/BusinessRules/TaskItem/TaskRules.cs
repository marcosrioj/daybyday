using DayByDay.Planning.Common.Domain.Models;

namespace DayByDay.Planning.Common.Domain.BusinessRules.TaskItem;

public static class TaskRules
{
    public static bool Valid(TaskItemContent item) =>
        item.Id != Guid.Empty
        && HasValidText(item)
        && item.Priority is >= 0 and <= 3
        && item.Kind is "task" or "event" or "note"
        && HasValidSchedule(item);

    private static bool HasValidText(TaskItemContent item) =>
        !string.IsNullOrWhiteSpace(item.Title)
        && item.Title.Length <= 240
        && item.Description is { Length: <= 10_000 }
        && item.ListName is { Length: <= 80 }
        && item.Tags is { Length: <= 256 };

    private static bool HasValidSchedule(TaskItemContent item) =>
        item.Recurrence is "none" or "daily" or "weekly" or "monthly"
        && (item.Kind != "event" || item.StartUtc != null || item.DueDate != null)
        && (item.EndUtc == null || item.StartUtc < item.EndUtc);

    public static TaskItemContent? Next(TaskItemContent original, TaskItemContent item)
    {
        var justCompleted = !original.Completed && item.Completed;
        if (item.Kind != "task" || !justCompleted || item.Archived)
        {
            return null;
        }

        if (item.Recurrence == "none" || item.DueDate is not { } date)
        {
            return null;
        }

        var next = item.Recurrence switch
        {
            "daily" => date.AddDays(1),
            "weekly" => date.AddDays(7),
            _ => date.AddMonths(1),
        };
        var days = next.DayNumber - date.DayNumber;
        return item with
        {
            Id = Guid.NewGuid(),
            DueDate = next,
            StartUtc = item.StartUtc?.AddDays(days),
            EndUtc = item.EndUtc?.AddDays(days),
            Completed = false,
            Version = 1,
        };
    }

    public static DateOnly? LocalDate(DateTimeOffset? startUtc, DateOnly? dueDate, TimeZoneInfo zone) =>
        startUtc is { } instant
            ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime)
            : dueDate;
}
