using DayByDay.Automation.Business.Run.Models;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Common.Domain.BusinessRules.TaskItem;

namespace DayByDay.Automation.Business.Run.Commands.ProcessDueRuns;

internal sealed class RunEvaluation(ITaskItemService planning, TimeProvider clock)
{
    private const int ItemLimit = 200;
    private const int ReviewLimit = 20;

    public async Task<Outcome> Calculate(Ticket ticket, int failures, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(ticket.Zone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var items = ticket.Simulate ? SampleTasks(today) : await planning.List(0, ItemLimit, ct);
        var active = items.Where(item => !item.Archived).ToArray();
        var tasks = active.Where(item => item.Kind == "task").ToArray();
        var pending = tasks.Where(task => !task.Completed).ToArray();

        var summary = ticket switch
        {
            { Simulate: true } => "Simulation · ",
            { Late: true } => "Delayed run · ",
            _ => "",
        };
        if (items.Length == ItemLimit)
        {
            summary += $"Based on the {ItemLimit} most recent items. ";
        }

        TaskItemUpdateRequestDto[] changes = [];
        summary += ticket.Kind switch
        {
            "plan" => Plan(active, pending, zone, today),
            "review" => Review(pending, today, out changes),
            "weekly" => Weekly(tasks, today, failures),
            _ => throw new InvalidOperationException(),
        };
        return new(summary, changes, clock.GetUtcNow().AddHours(1));
    }

    private static TaskItemDto[] SampleTasks(DateOnly today) =>
        [
            new(Guid.NewGuid(), "Example A", DueDate: today.AddDays(-1)),
            new(Guid.NewGuid(), "Example B", DueDate: today, Completed: true),
        ];

    private static string Plan(TaskItemDto[] active, TaskItemDto[] pending, TimeZoneInfo zone, DateOnly today)
    {
        var events = active
            .Where(item =>
                item.Kind == "event" && TaskRules.LocalDate(item.StartUtc, item.DueDate, zone) == today
            )
            .ToArray();
        var conflicts = events.Count(item => events.Any(other => Overlap(item, other)));
        var due = pending.Count(task => task.DueDate <= today);
        return $"{today:MM-dd} · {events.Length} appointments ({conflicts} overlapping), "
            + $"{due} tasks due by today.";
    }

    private static bool Overlap(TaskItemDto item, TaskItemDto other) =>
        item.Id != other.Id && item.StartUtc < other.EndUtc && item.EndUtc > other.StartUtc;

    private static string Review(
        TaskItemDto[] pending,
        DateOnly today,
        out TaskItemUpdateRequestDto[] changes
    )
    {
        var overdue = pending
            .Where(task => task.DueDate < today && task.StartUtc == null)
            .Take(ReviewLimit)
            .ToArray();
        changes = overdue.Select(task => Reschedule(task, today)).ToArray();
        if (changes.Length == 0)
        {
            return "No overdue tasks.";
        }

        var dates = overdue.Select(task => $"{task.Title} · {task.DueDate:MM-dd} → {today:MM-dd}");
        return $"Move to {today:yyyy-MM-dd} (up to {ReviewLimit} tasks without a time):\n"
            + string.Join("\n", dates);
    }

    private static TaskItemUpdateRequestDto Reschedule(TaskItemDto task, DateOnly dueDate) =>
        new(
            task.Id,
            task.Title,
            task.Description,
            task.ListName,
            task.Tags,
            task.Priority,
            dueDate,
            task.StartUtc,
            task.EndUtc,
            task.Kind,
            task.Recurrence,
            task.Completed,
            task.Archived,
            task.Version
        );

    private static string Weekly(TaskItemDto[] tasks, DateOnly today, int failures)
    {
        var week = tasks.Where(task => task.DueDate >= today.AddDays(-6) && task.DueDate <= today).ToArray();
        var completed = week.Count(task => task.Completed);
        var pending = week.Length - completed;
        return $"Due in the past 7 days · {completed} completed, {pending} pending, "
            + $"{failures} recent failures.";
    }
}
