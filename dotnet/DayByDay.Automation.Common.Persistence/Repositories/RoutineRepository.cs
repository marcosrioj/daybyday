using System.Text.Json;
using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Automation.Common.Persistence.Entities;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Automation.Common.Persistence.Repositories;

internal sealed class RoutineRepository(AutomationDbContext db) : IRoutineRepository
{
    public Task<int> Count(CancellationToken ct) => db.Routines.CountAsync(ct);

    public async Task<RoutineDefinition?> Get(Guid id, CancellationToken ct)
    {
        var row = await db
            .Routines.AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new { r.Version, r.Definition })
            .FirstOrDefaultAsync(ct);
        return row == null ? null : Read(id, row.Version, row.Definition);
    }

    public async Task<IReadOnlyList<RoutineDefinition>> List(CancellationToken ct)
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
                        .SetProperty(r => r.Definition, row.Definition),
                ct
            );
        if (updated != 1)
        {
            throw ApiErrorException.Conflict;
        }
    }

    public async Task Advance(RoutineDefinition schedule, CancellationToken ct)
    {
        var definition = JsonSerializer.Serialize(schedule);
        var updated = await db
            .Routines.Where(r => r.Id == schedule.Id && r.Version == schedule.Version)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.Definition, definition), ct);
        if (updated != 1)
        {
            throw ApiErrorException.Conflict;
        }
    }

    private static RoutineDefinition Read(Guid id, int version, string definition)
    {
        var schedule = JsonSerializer.Deserialize<RoutineDefinition>(definition);
        if (schedule == null || schedule.Id != id || schedule.Version != version)
        {
            throw ApiErrorException.Conflict;
        }
        return schedule;
    }

    private static RoutineRow CreateRow(RoutineDefinition definition) =>
        new()
        {
            Id = definition.Id,
            Version = definition.Version,
            Definition = JsonSerializer.Serialize(definition),
        };
}
