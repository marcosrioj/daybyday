using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Domain.BusinessRules.Run;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Planning.Common.Persistence.Abstractions;
using DayByDay.Planning.Portal.Business.TaskItem.Abstractions;
using DayByDay.Security;
using MediatR;
using Npgsql;

namespace DayByDay.Automation.Business.Run.Commands.ProcessDueRuns;

internal sealed class RunsProcessDueRunsCommandHandler(
    IAutomationTransaction transactions, IRoutineRepository routines, IRunStore runs,
    IPlanningTransaction planningTransaction, ITaskItemService planning,
    NpgsqlConnection connection, Vault vault, TimeProvider clock, RunEvaluation evaluation)
    : IRequestHandler<RunsProcessDueRunsCommand, bool>
{
    public async Task<bool> Handle(RunsProcessDueRunsCommand command, CancellationToken ct)
    {
        await using var tx = await transactions.Begin(ct);
        await planningTransaction.Join(tx, ct);
        var schedules = await routines.List(ct);
        await EnqueueDue(schedules, ct);
        if (vault.Active)
            await ProcessNext(tx, schedules, ct);
        else
            await WaitForUnlock(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private async Task EnqueueDue(IReadOnlyList<Schedule> schedules, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        foreach (var schedule in schedules.Where(s => !s.Paused && s.NextUtc <= now))
        {
            await runs.Enqueue(schedule, Guid.NewGuid(), schedule.NextUtc, false, ct);
            var nextUtc = Timeline.Preview(schedule.Cron, schedule.Zone, now)[0];
            await routines.Advance(schedule with
            {
                NextUtc = nextUtc
            }, ct);
        }
    }

    private async Task WaitForUnlock(CancellationToken ct)
    {
        await using var waiting = new NpgsqlCommand(
            "update automation.runs set status='waiting_for_unlock' where status='queued'", connection);
        await waiting.ExecuteNonQueryAsync(ct);
    }

    private async Task ProcessNext(NpgsqlTransaction tx, IReadOnlyList<Schedule> schedules, CancellationToken ct)
    {
        using var work = CancellationTokenSource.CreateLinkedTokenSource(ct, vault.Authorize(null, true));
        work.CancelAfter(TimeSpan.FromSeconds(15));
        await using var next = new NpgsqlCommand("""
            select id from automation.runs where status in ('queued','waiting_for_unlock')
            order by scheduled_utc,id limit 1 for update skip locked
            """, connection);
        if (await next.ExecuteScalarAsync(ct) is not Guid id)
            return;

        await tx.SaveAsync("execute_run", ct);
        try
        {
            await Process(id, schedules, work.Token);
            work.Token.ThrowIfCancellationRequested();
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Roll back only the attempted effect. A bad ticket must not block the next run.
            await tx.RollbackAsync("execute_run", ct);
            await using var failed = new NpgsqlCommand(vault.Active ?
                "update automation.runs set status='failed',finished_utc=now() where id=$1" :
                "update automation.runs set status='waiting_for_unlock' where id=$1", connection);
            failed.Parameters.AddWithValue(id);
            await failed.ExecuteNonQueryAsync(ct);
        }
    }

    private async Task Process(Guid id, IReadOnlyList<Schedule> schedules, CancellationToken ct)
    {
        var run = await runs.GetForUpdate(id, ct);
        RunRules.RequirePending(run.Status);
        var ticket = run.Ticket;
        if (run.Result != null || !schedules.Any(s => s.Id == ticket.RoutineId && s.Version == ticket.Version))
        {
            await runs.SetStatus(id, "cancelled", run.Result, ct);
            return;
        }

        var failures = ticket.Simulate ? 0 : await CountRecentFailures(ct);
        var output = await evaluation.Calculate(ticket, failures, ct);
        var status = !ticket.Simulate && output.Changes.Length > 0 ? "waiting_for_approval" : "completed";
        if (ticket.Kind == "weekly" && !ticket.Simulate)
            await planning.Create(new(id, "Revisão semanal", output.Summary, Kind: "note"), ct);
        await runs.SetStatus(id, status, output, ct);
    }

    private async Task<int> CountRecentFailures(CancellationToken ct)
    {
        await using var query = new NpgsqlCommand(
            "select count(*) from automation.runs where status='failed' and scheduled_utc >= $1", connection);
        query.Parameters.AddWithValue(clock.GetUtcNow().AddDays(-7));
        return Convert.ToInt32(await query.ExecuteScalarAsync(ct));
    }
}
