using System.Text.Json;
using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Business.Run.Models;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Automation.Common.Persistence.Entities;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Automation.Business.Run.Persistence;

internal sealed class RunStore(AutomationDbContext db, TimeProvider clock) : IRunStore
{
    public async Task<bool> Enqueue(
        RoutineDefinition schedule,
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
                Status = "queued",
                Ticket = JsonSerializer.Serialize(ticket),
            }
        );
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<Ticket?> GetTicket(Guid id, CancellationToken ct)
    {
        var json = await db
            .Runs.AsNoTracking()
            .Where(row => row.Id == id)
            .Select(row => row.Ticket)
            .FirstOrDefaultAsync(ct);
        return json == null ? null : JsonSerializer.Deserialize<Ticket>(json);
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
        var ticket = JsonSerializer.Deserialize<Ticket>(run.Ticket);
        if (ticket == null || ticket.RoutineId != run.RoutineId)
        {
            throw ApiErrorException.Conflict;
        }
        return new(id, run.Status, ticket, run.Result);
    }

    public async Task SetStatus(RunState run, string status, string? result, CancellationToken ct)
    {
        var finishedUtc = clock.GetUtcNow();
        var updated = await db
            .Runs.Where(row =>
                row.Id == run.Id && row.RoutineId == run.Ticket.RoutineId && row.Status == run.Status
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(row => row.Status, status)
                        .SetProperty(row => row.FinishedUtc, finishedUtc)
                        .SetProperty(row => row.Result, result),
                ct
            );
        if (updated != 1)
        {
            throw ApiErrorException.Conflict;
        }
    }
}
