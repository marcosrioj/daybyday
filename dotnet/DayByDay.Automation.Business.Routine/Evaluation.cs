using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning;
using DayByDay.Planning.Common.Domain;

namespace DayByDay.Automation;

internal sealed record Outcome(string Summary, TaskItemDto[] Changes, DateTimeOffset ExpiresUtc);
internal sealed class Evaluation(TaskItemService planning, TimeProvider clock)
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
        TaskItemDto[] changes = [];
        switch (ticket.Kind)
        {
            case "plan":
                var events = active.Where(x => x.Kind == "event" && TaskRules.LocalDate(x, zone) == today).ToArray();
                var conflicts = events.Count(x => events.Any(y => x.Id != y.Id && x.StartUtc < y.EndUtc && x.EndUtc > y.StartUtc));
                summary += $"{today:dd/MM} · {events.Length} compromissos ({conflicts} em conflito), {pending.Count(t => t.DueDate <= today)} tarefas até hoje.";
                break;
            case "review":
                changes = pending.Where(x => x.DueDate < today && x.StartUtc == null).Take(20).Select(x => x with { DueDate = today }).ToArray();
                summary += changes.Length == 0 ? "Sem prazos pendentes." : $"Mover para {today:dd/MM/yyyy} (até 20 tarefas sem hora):\n" +
                    string.Join("\n", changes.Select(x => $"{x.Title} · {tasks.First(t => t.Id == x.Id).DueDate:dd/MM} → {today:dd/MM}"));
                break;
            case "weekly":
                var week = tasks.Where(x => x.DueDate >= today.AddDays(-6) && x.DueDate <= today).ToArray();
                summary += $"Últimos 7 dias por prazo · {week.Count(x => x.Completed)} concluídas, {week.Count(x => !x.Completed)} pendentes, {failures} falhas.";
                break;
            default:
                throw new InvalidOperationException();
        }
        return new(summary, changes, clock.GetUtcNow().AddHours(1));
    }
}
