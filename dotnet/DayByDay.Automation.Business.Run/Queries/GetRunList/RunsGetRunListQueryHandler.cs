using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Models.Automation.Dtos.Run;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Automation.Business.Run.Queries.GetRunList;

public sealed class RunsGetRunListQueryHandler(AutomationDbContext db)
    : IRequestHandler<RunsGetRunListQuery, RunDto[]>
{
    public async Task<RunDto[]> Handle(RunsGetRunListQuery query, CancellationToken ct)
    {
        var runs = await db
            .Runs.AsNoTracking()
            .OrderByDescending(row => row.ScheduledUtc)
            .ThenBy(row => row.Id)
            .Take(100)
            .Select(row => new
            {
                row.Id,
                row.RoutineId,
                row.ScheduledUtc,
                row.FinishedUtc,
                row.Status,
                row.Result,
            })
            .ToArrayAsync(ct);

        return runs.Select(run => new RunDto(
                run.Id,
                run.RoutineId,
                run.ScheduledUtc,
                run.FinishedUtc,
                run.Status,
                run.Result ?? ""
            ))
            .ToArray();
    }
}
