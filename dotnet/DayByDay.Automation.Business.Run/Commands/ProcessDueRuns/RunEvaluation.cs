using DayByDay.Automation.Business.Run.Models;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Common.Domain.BusinessRules.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;

namespace DayByDay.Automation.Business.Run.Commands.ProcessDueRuns;

internal sealed class RunEvaluation(ITaskItemService planning, TimeProvider clock)
{
    public async Task<Outcome> Calculate(Ticket ticket, int failures, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(ticket.Zone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        TaskItemDto[] items = ticket.Simulate
            ? [new(Guid.NewGuid(), "Example A", DueDate: today.AddDays(-1)), new(Guid.NewGuid(), "Example B", DueDate: today, Completed: true)]
            : await planning.List(0, 200, ct);
        var active = items.Where(x => !x.Archived).ToArray();
        var tasks = active.Where(x => x.Kind == "task").ToArray();
        var pending = tasks.Where(x => !x.Completed).ToArray();
        var summary = ticket.Simulate ? "Simulation · " : ticket.Late ? "Delayed run · " : "";
        if (items.Length == 200)
            summary += "Based on the 200 most recent items. ";

        TaskItemUpdateRequestDto[] changes = [];
        summary += ticket.Kind switch
        {
            "plan" => Plan(active, pending, zone, today),
            "review" => Review(pending, today, out changes),
            "weekly" => Weekly(tasks, today, failures),
            _ => throw new InvalidOperationException()
        };
        return new(summary, changes, clock.GetUtcNow().AddHours(1));
    }

    private static string Plan(TaskItemDto[] active, TaskItemDto[] pending, TimeZoneInfo zone, DateOnly today)
    {
        var events = active.Where(x => x.Kind == "event" && TaskRules.LocalDate(x.StartUtc, x.DueDate, zone) == today).ToArray();
        var conflicts = events.Count(x => events.Any(y => x.Id != y.Id && x.StartUtc < y.EndUtc && x.EndUtc > y.StartUtc));
        return $"{today:MM-dd} · {events.Length} appointments ({conflicts} overlapping), {pending.Count(t => t.DueDate <= today)} tasks due by today.";
    }

    private static string Review(TaskItemDto[] pending, DateOnly today, out TaskItemUpdateRequestDto[] changes)
    {
        var overdue = pending.Where(x => x.DueDate < today && x.StartUtc == null).Take(20).ToArray();
        changes = overdue.Select(x => new TaskItemUpdateRequestDto(x.Id, x.Title, x.Description, x.ListName,
            x.Tags, x.Priority, today, x.StartUtc, x.EndUtc, x.Kind, x.Recurrence, x.Completed, x.Archived, x.Version)).ToArray();
        return changes.Length == 0 ? "No overdue tasks." : $"Move to {today:yyyy-MM-dd} (up to 20 tasks without a time):\n" +
            string.Join("\n", overdue.Select(x => $"{x.Title} · {x.DueDate:MM-dd} → {today:MM-dd}"));
    }

    private static string Weekly(TaskItemDto[] tasks, DateOnly today, int failures)
    {
        var week = tasks.Where(x => x.DueDate >= today.AddDays(-6) && x.DueDate <= today).ToArray();
        return $"Due in the past 7 days · {week.Count(x => x.Completed)} completed, {week.Count(x => !x.Completed)} pending, {failures} recent failures.";
    }
}
