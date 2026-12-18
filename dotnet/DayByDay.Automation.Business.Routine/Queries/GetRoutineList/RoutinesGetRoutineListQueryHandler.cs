using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Models.Automation.Dtos.Routine;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Automation.Business.Routine.Queries.GetRoutineList;

public sealed class RoutinesGetRoutineListQueryHandler(
    IRoutineRepository routines,
    Vault vault,
    TimeProvider clock
) : IRequestHandler<RoutinesGetRoutineListQuery, RoutineDto[]>
{
    public async Task<RoutineDto[]> Handle(RoutinesGetRoutineListQuery query, CancellationToken ct)
    {
        var rows = await routines.List(ct);

        // Names are encrypted. Sort the bounded result set only after decrypting it.
        var now = clock.GetUtcNow();
        return rows.Select(s => new RoutineDto(
                s.Id,
                s.Version,
                s.Kind,
                vault.Decrypt<string>($"name/{s.Id}/{s.Version}", s.Name),
                s.Cron,
                s.Zone,
                s.Paused,
                Timeline.Preview(s.Cron, s.Zone, now)
            ))
            .OrderBy(r => r.Name)
            .ToArray();
    }
}
