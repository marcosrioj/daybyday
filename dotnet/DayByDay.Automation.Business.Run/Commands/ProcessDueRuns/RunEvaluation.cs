using DayByDay.Automation.Business.Run.Models;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Common.Domain.BusinessRules.TaskItem;
using DayByDay.Planning.Portal.Business.TaskItem.Abstractions;

namespace DayByDay.Automation.Business.Run.Commands.ProcessDueRuns;

internal sealed class RunEvaluation(ITaskItemService planning, TimeProvider clock)
{
    public async Task<Outcome> Calculate(Ticket ticket, int failures, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(ticket.Zone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        TaskItemDto[] items = ticket.Simulate
            ? [new(Guid.NewGuid(), "Exemplo A", DueDate: today.AddDays(-1)), new(Guid.NewGuid(), "Exemplo B", DueDate: today, Completed: true)]
            : await planning.List(0, 200, ct);
        var active = items.Where(x => !x.Archived).ToArray();
        var tasks = active.Where(x => x.Kind == "task").ToArray();
        var pending = tasks.Where(x => !x.Completed).ToArray();
        var summary = ticket.Simulate ? "Simulação · " : ticket.Late ? "Após atraso · " : "";
        if (items.Length == 200)
            summary += "Amostra de até 200 itens. ";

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
        return $"{today:dd/MM} · {events.Length} compromissos ({conflicts} em conflito), {pending.Count(t => t.DueDate <= today)} tarefas até hoje.";
    }

    private static string Review(TaskItemDto[] pending, DateOnly today, out TaskItemUpdateRequestDto[] changes)
    {
        var overdue = pending.Where(x => x.DueDate < today && x.StartUtc == null).Take(20).ToArray();
        changes = overdue.Select(x => new TaskItemUpdateRequestDto(x.Id, x.Title, x.Description, x.ListName,
            x.Tags, x.Priority, today, x.StartUtc, x.EndUtc, x.Kind, x.Recurrence, x.Completed, x.Archived, x.Version)).ToArray();
        return changes.Length == 0 ? "Sem prazos pendentes." : $"Mover para {today:dd/MM/yyyy} (até 20 tarefas sem hora):\n" +
            string.Join("\n", overdue.Select(x => $"{x.Title} · {x.DueDate:dd/MM} → {today:dd/MM}"));
    }

    private static string Weekly(TaskItemDto[] tasks, DateOnly today, int failures)
    {
        var week = tasks.Where(x => x.DueDate >= today.AddDays(-6) && x.DueDate <= today).ToArray();
        return $"Últimos 7 dias por prazo · {week.Count(x => x.Completed)} concluídas, {week.Count(x => !x.Completed)} pendentes, {failures} falhas.";
    }
}
