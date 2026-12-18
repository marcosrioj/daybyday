using DayByDay.Automation.Business.Run.Models;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;

namespace DayByDay.Automation.Business.Run.Commands.ProcessDueRuns;

internal sealed class RunEvaluation(ITaskItemService planning, IGoogleTasksService google, TimeProvider clock)
{
    private const int ItemLimit = 200;
    private const int ReviewLimit = 20;

    public async Task<Outcome> Calculate(Ticket ticket, int failures, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(ticket.Zone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var summary = ticket switch
        {
            { Simulate: true } => "Simulation · ",
            { Late: true } => "Delayed run · ",
            _ => "",
        };
        TaskItemDto[] tasks;
        if (ticket.Simulate)
        {
            tasks = SampleTasks(today);
        }
        else if (LocalTaskFixture.Enabled)
        {
            var items = await planning.List(0, ItemLimit, ct);
            tasks = items.Where(item => !item.Archived).ToArray();
        }
        else
        {
            var page = await google.List(ct);
            if (!page.Connected)
            {
                throw new InvalidOperationException("Google Tasks is disconnected.");
            }
            // Project only the two fields used for counts. Never store provider content in a run.
            tasks = page
                .Tasks.Select(task => new TaskItemDto(
                    Guid.Empty,
                    "",
                    DueDate: task.DueDate,
                    Completed: task.Completed
                ))
                .ToArray();
        }

        var pending = tasks.Where(task => !task.Completed).ToArray();
        TaskItemUpdateRequestDto[] changes = [];
        summary += ticket.Kind switch
        {
            "plan" => Plan(pending, today),
            "review" when LocalTaskFixture.Enabled && !ticket.Simulate => Review(pending, today, out changes),
            "review" => $"{pending.Count(task => task.DueDate < today)} overdue tasks.",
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

    private static string Plan(TaskItemDto[] pending, DateOnly today)
    {
        var due = pending.Count(task => task.DueDate == today);
        var overdue = pending.Count(task => task.DueDate < today);
        return $"{today:MM-dd} · {due} due today, {overdue} overdue.";
    }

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
