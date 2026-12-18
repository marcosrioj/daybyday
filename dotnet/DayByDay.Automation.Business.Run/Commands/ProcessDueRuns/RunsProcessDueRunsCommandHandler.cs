using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Business.Run.Evaluation;
using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Domain.BusinessRules.Run;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Automation.Business.Run.Commands.ProcessDueRuns;

internal sealed class RunsProcessDueRunsCommandHandler(
    IAutomationTransaction transactions,
    IRoutineRepository routines,
    IRunStore runs,
    AutomationDbContext db,
    TimeProvider clock,
    RunEvaluation evaluation
) : IRequestHandler<RunsProcessDueRunsCommand, bool>
{
    public async Task<bool> Handle(RunsProcessDueRunsCommand command, CancellationToken ct)
    {
        await using var tx = await transactions.Begin(ct);
        var schedules = await routines.List(ct);
        await EnqueueDue(schedules, ct);
        await ProcessNext(tx, schedules, ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private async Task EnqueueDue(IReadOnlyList<RoutineDefinition> schedules, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        foreach (var schedule in schedules.Where(s => !s.Paused && s.NextUtc <= now))
        {
            await runs.Enqueue(schedule, Guid.NewGuid(), schedule.NextUtc, false, ct);
            var nextUtc = Timeline.Preview(schedule.Cron, schedule.Zone, now)[0];
            await routines.Advance(schedule with { NextUtc = nextUtc }, ct);
        }
    }

    private async Task ProcessNext(
        IDbContextTransaction tx,
        IReadOnlyList<RoutineDefinition> schedules,
        CancellationToken ct
    )
    {
        using var work = CancellationTokenSource.CreateLinkedTokenSource(ct);
        work.CancelAfter(TimeSpan.FromSeconds(15));
        var next = await db
            .Runs.AsNoTracking()
            .Where(row => row.Status == "queued")
            .OrderBy(row => row.ScheduledUtc)
            .ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.Status })
            .FirstOrDefaultAsync(ct);
        if (next == null)
        {
            return;
        }

        await tx.CreateSavepointAsync("execute_run", ct);
        try
        {
            await Process(next.Id, schedules, work.Token);
            work.Token.ThrowIfCancellationRequested();
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Preserve queued occurrences, but undo any effects of this attempt.
            await tx.RollbackToSavepointAsync("execute_run", ct);
            await RecordInterruption(next.Id, next.Status, ct);
        }
    }

    private async Task RecordInterruption(Guid id, string previousStatus, CancellationToken ct)
    {
        var finishedUtc = clock.GetUtcNow();
        var updated = await db
            .Runs.Where(row => row.Id == id && row.Status == previousStatus)
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(row => row.Status, "failed")
                        .SetProperty(row => row.FinishedUtc, finishedUtc),
                ct
            );
        if (updated != 1)
        {
            throw ApiErrorException.Conflict;
        }
    }

    private async Task Process(Guid id, IReadOnlyList<RoutineDefinition> schedules, CancellationToken ct)
    {
        var run = await runs.Get(id, ct);
        RunRules.RequirePending(run.Status);
        var ticket = run.Ticket;
        if (
            run.Result != null
            || !schedules.Any(s => s.Id == ticket.RoutineId && s.Version == ticket.Version)
        )
        {
            await runs.SetStatus(run, "cancelled", run.Result, ct);
            return;
        }

        var failures = ticket.Simulate ? 0 : await CountRecentFailures(ct);
        var output = await evaluation.Calculate(ticket, failures, ct);
        await runs.SetStatus(run, "completed", output, ct);
    }

    private Task<int> CountRecentFailures(CancellationToken ct)
    {
        var since = clock.GetUtcNow().AddDays(-7);
        return db.Runs.CountAsync(row => row.Status == "failed" && row.ScheduledUtc >= since, ct);
    }
}
