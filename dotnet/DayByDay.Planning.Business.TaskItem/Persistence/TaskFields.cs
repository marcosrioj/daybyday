using System.Globalization;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Common.Persistence.Entities;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// The fields of a task that the activity log compares before and after a change.
internal sealed record TaskFields(
    string Title,
    string Description,
    DateOnly? Due,
    DateOnly? Deadline,
    string? Parent,
    bool Completed,
    short Priority,
    int? Estimate,
    string? Reminders,
    string? Recurrence
)
{
    public static TaskFields Of(TaskEntry row) =>
        new(
            row.Title,
            row.Description,
            row.DueDate,
            row.Deadline,
            row.ParentId?.ToString("D"),
            row.Completed,
            row.Priority,
            row.EstimateMinutes,
            Text(
                string.Join(
                    ", ",
                    PlanningJson
                        .TaskReminders(row.RemindersJson)
                        .Select(item =>
                            item.AtUtc.UtcDateTime.ToString(
                                "yyyy-MM-dd HH:mm:ss' UTC'",
                                CultureInfo.InvariantCulture
                            )
                        )
                )
            ),
            row.RecurrenceRule
        );

    private static string? Text(string? value) => string.IsNullOrEmpty(value) ? null : value;

    internal static string? Date(DateOnly? value) =>
        value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public FieldChange[] Changes(TaskFields? after) =>
        [
            new("Title", Text(Title), Text(after?.Title)),
            new("Description", Text(Description), Text(after?.Description)),
            new("Scheduled date", Date(Due), Date(after?.Due)),
            new("Deadline", Date(Deadline), Date(after?.Deadline)),
            new("Parent task", Parent, after == null ? null : after.Parent),
            new(
                "Status",
                Completed ? "Completed" : "Open",
                after == null ? null
                    : after.Completed ? "Completed"
                    : "Open"
            ),
            new(
                "Priority",
                Priority == 0 ? null : Priority.ToString(CultureInfo.InvariantCulture),
                after == null || after.Priority == 0
                    ? null
                    : after.Priority.ToString(CultureInfo.InvariantCulture)
            ),
            new(
                "Estimate (minutes)",
                Estimate?.ToString(CultureInfo.InvariantCulture),
                after?.Estimate?.ToString(CultureInfo.InvariantCulture)
            ),
            new("Reminders", Reminders, after?.Reminders),
            new("Repeat rule", Recurrence, after?.Recurrence),
        ];
}
