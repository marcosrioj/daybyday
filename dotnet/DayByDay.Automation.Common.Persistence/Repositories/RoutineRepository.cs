using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Automation.Common.Persistence.Entities;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Automation.Common.Persistence.Repositories;

internal sealed class RoutineRepository(AutomationDbContext db, Machine machine, Vault vault)
    : IRoutineRepository
{
    public Task<int> Count(CancellationToken ct) => db.Routines.CountAsync(ct);

    public async Task<Schedule?> Get(Guid id, CancellationToken ct)
    {
        var row = await db
            .Routines.AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new { r.Version, r.Definition })
            .FirstOrDefaultAsync(ct);
        return row == null ? null : Read(id, row.Version, row.Definition);
    }

    public async Task<IReadOnlyList<Schedule>> List(CancellationToken ct)
    {
        var rows = await db
            .Routines.AsNoTracking()
            .OrderBy(r => r.Id)
            .Take(RoutineRules.MaximumCount)
            .Select(r => new
            {
                r.Id,
                r.Version,
                r.Definition,
            })
            .ToArrayAsync(ct);
        return rows.Select(r => Read(r.Id, r.Version, r.Definition)).ToArray();
    }

    public async Task Insert(RoutineDefinition definition, CancellationToken ct)
    {
        db.Routines.Add(CreateRow(definition));
        await db.SaveChangesAsync(ct);
    }

    public async Task Update(RoutineDefinition definition, CancellationToken ct)
    {
        var row = CreateRow(definition);
        var updated = await db
            .Routines.Where(r => r.Id == row.Id && r.Version == row.Version - 1)
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(r => r.Version, row.Version)
                        .SetProperty(r => r.Definition, row.Definition)
                        .SetProperty(r => r.Snapshot, row.Snapshot),
                ct
            );
        if (updated != 1)
        {
            throw ApiErrorException.Conflict;
        }
    }

    public async Task Advance(Schedule schedule, CancellationToken ct)
    {
        var definition = Protect(schedule);
        var updated = await db
            .Routines.Where(r => r.Id == schedule.Id && r.Version == schedule.Version)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.Definition, definition), ct);
        if (updated != 1)
        {
            throw ApiErrorException.Conflict;
        }
    }

    private Schedule Read(Guid id, int version, byte[] definition) =>
        machine.Verify<Schedule>($"schedule/{id}/{version}", definition);

    private byte[] Protect(Schedule schedule) =>
        machine.Protect($"schedule/{schedule.Id}/{schedule.Version}", schedule);

    private RoutineRow CreateRow(RoutineDefinition definition)
    {
        var name = vault.Encrypt($"name/{definition.Id}/{definition.Version}", definition.Name);
        var schedule = new Schedule(
            definition.Id,
            definition.Version,
            definition.Kind,
            name,
            definition.Cron,
            definition.Zone,
            definition.Paused,
            definition.NextUtc
        );
        var snapshot = new RoutineSnapshot(
            definition.Id,
            definition.Version,
            definition.Kind,
            definition.Name,
            definition.Cron,
            definition.Zone,
            true,
            []
        );
        return new RoutineRow
        {
            Id = definition.Id,
            Version = definition.Version,
            Definition = Protect(schedule),
            Snapshot = vault.Encrypt($"snapshot/{definition.Id}/{definition.Version}", snapshot),
        };
    }
}
