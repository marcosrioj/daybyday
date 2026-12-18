using DayByDay.Automation.Business.Run.Models;
using DayByDay.Automation.Common.Domain.BusinessRules.Run;
using DayByDay.Planning.Business.TaskItem.Abstractions;

namespace DayByDay.Automation.Business.Run.Evaluation;

internal sealed class RunEvaluation(IGoogleTasksService google, TimeProvider clock)
{
    private sealed record TaskStatus(DateOnly? DueDate, bool Completed);

    public async Task<string> Calculate(Ticket ticket, int failures, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(ticket.Zone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var tasks = ticket.Simulate
            ? new TaskStatus[] { new(today.AddDays(-1), false), new(today, true) }
            : await ReadTasks(ct);

        var pending = tasks.Where(task => !task.Completed).ToArray();
        var prefix =
            ticket.Simulate ? "Simulation · "
            : ticket.Late ? "Delayed run · "
            : "";
        return prefix
            + (
                ticket.Kind switch
                {
                    "plan" => Plan(pending, today),
                    "review" => $"{pending.Count(task => task.DueDate < today)} overdue tasks.",
                    "weekly" => Weekly(tasks, today, failures),
                    _ => throw new InvalidOperationException(),
                }
            );
    }

    private async Task<TaskStatus[]> ReadTasks(CancellationToken ct)
    {
        var page = await google.List(ct);
        if (!page.Connected)
        {
            throw new InvalidOperationException("Google Tasks is disconnected.");
        }

        return page
            .Tasks.Select(t => new TaskStatus(RunRules.ActionDate(t.DueDate, t.Deadline), t.Completed))
            .ToArray();
    }

    private static string Plan(TaskStatus[] pending, DateOnly today)
    {
        var due = pending.Count(task => task.DueDate == today);
        var overdue = pending.Count(task => task.DueDate < today);
        return $"{today:MM-dd} · {due} due today, {overdue} overdue.";
    }

    private static string Weekly(TaskStatus[] tasks, DateOnly today, int failures)
    {
        var week = tasks.Where(task => task.DueDate >= today.AddDays(-6) && task.DueDate <= today).ToArray();
        var completed = week.Count(task => task.Completed);
        var pending = week.Length - completed;
        return $"Due in the past 7 days · {completed} completed, {pending} pending, "
            + $"{failures} recent failures.";
    }
}
