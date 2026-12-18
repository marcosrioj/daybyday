using DayByDay.Models.Planning.Dtos.TaskItem;

namespace DayByDay.Planning.Common.Domain;

public static class TaskRules
{
    public static bool Valid(TaskItemDto item) =>
        item.Id != Guid.Empty && !string.IsNullOrWhiteSpace(item.Title) && item.Title.Length <= 240 &&
        item.Description is { Length: <= 10000 } && item.ListName is { Length: <= 80 } && item.Tags is { Length: <= 256 } &&
        item.Priority is >= 0 and <= 3 && item.Kind is "task" or "event" or "note" &&
        item.Recurrence is "none" or "daily" or "weekly" or "monthly" &&
        (item.Kind != "event" || item.StartUtc != null || item.DueDate != null) &&
        (item.EndUtc == null || item.StartUtc < item.EndUtc);

    public static TaskItemDto? Next(TaskItemDto original, TaskItemDto item)
    {
        if (item.Kind != "task" || original.Completed || !item.Completed || item.Archived || item.Recurrence == "none" || item.DueDate is not { } date)
            return null;
        var next = item.Recurrence switch
        {
            "daily" => date.AddDays(1),
            "weekly" => date.AddDays(7),
            _ => date.AddMonths(1)
        };
        var days = next.DayNumber - date.DayNumber;
        return item with
        {
            Id = Guid.NewGuid(),
            DueDate = next,
            StartUtc = item.StartUtc?.AddDays(days),
            EndUtc = item.EndUtc?.AddDays(days),
            Completed = false,
            Version = 1
        };
    }
    public static DateOnly? LocalDate(TaskItemDto item, TimeZoneInfo zone) => item.StartUtc is { } instant
        ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime) : item.DueDate;
}
