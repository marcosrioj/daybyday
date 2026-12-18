using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Business.Run.Models;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Automation.Common.Persistence.Entities;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Automation.Business.Run.Persistence;

internal sealed class RunStore(AutomationDbContext db, Machine machine, Vault vault, TimeProvider clock)
    : IRunStore
{
    public async Task<bool> Enqueue(
        Schedule schedule,
        Guid id,
        DateTimeOffset atUtc,
        bool simulate,
        CancellationToken ct
    )
    {
        // Both callers hold the scheduler transaction lock. Detect a retry of an ID or a due occurrence.
        if (
            await db.Runs.AnyAsync(
                row => row.Id == id || (row.RoutineId == schedule.Id && row.ScheduledUtc == atUtc),
                ct
            )
        )
        {
            return false;
        }

        var ticket = new Ticket(
            schedule.Id,
            schedule.Version,
            schedule.Kind,
            schedule.Zone,
            atUtc,
            simulate,
            clock.GetUtcNow() - atUtc > TimeSpan.FromMinutes(1)
        );
        db.Runs.Add(
            new RunRow
            {
                Id = id,
                RoutineId = schedule.Id,
                ScheduledUtc = atUtc,
                Status = vault.Active ? "queued" : "waiting_for_unlock",
                Ticket = machine.Protect($"run/{id}", ticket),
            }
        );
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<Ticket?> GetTicket(Guid id, CancellationToken ct)
    {
        var bytes = await db
            .Runs.AsNoTracking()
            .Where(row => row.Id == id)
            .Select(row => row.Ticket)
            .FirstOrDefaultAsync(ct);
        return bytes is { Length: > 0 } ? machine.Verify<Ticket>($"run/{id}", bytes) : null;
    }

    public async Task<RunState> Get(Guid id, CancellationToken ct)
    {
        var run = await db
            .Runs.AsNoTracking()
            .Where(row => row.Id == id)
            .Select(row => new
            {
                row.RoutineId,
                row.Status,
                row.Ticket,
                row.Result,
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new ApiErrorException("missing_run", 404);
        // Recovery intentionally invalidates old capabilities.
        if (run.Ticket.Length == 0)
        {
            throw ApiErrorException.Conflict;
        }

        var ticket = machine.Verify<Ticket>($"run/{id}", run.Ticket);
        if (ticket.RoutineId != run.RoutineId)
        {
            throw ApiErrorException.Conflict;
        }

        var result = run.Result == null ? null : vault.Decrypt<Outcome>($"result/{id}", run.Result);
        return new(id, run.Status, ticket, result);
    }

    public async Task SetStatus(RunState run, string status, Outcome? result, CancellationToken ct)
    {
        var encrypted = result == null ? null : vault.Encrypt($"result/{run.Id}", result);
        DateTimeOffset? finishedUtc = status == "waiting_for_approval" ? null : clock.GetUtcNow();
        var updated = await db
            .Runs.Where(row =>
                row.Id == run.Id && row.RoutineId == run.Ticket.RoutineId && row.Status == run.Status
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(row => row.Status, status)
                        .SetProperty(row => row.FinishedUtc, finishedUtc)
                        .SetProperty(row => row.Result, encrypted),
                ct
            );
        if (updated != 1)
        {
            throw ApiErrorException.Conflict;
        }
    }
}
