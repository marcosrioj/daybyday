using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using MediatR;

namespace DayByDay.Automation.Business.Routine.Queries.GetRoutinePreview;

public sealed class RoutinesGetRoutinePreviewQueryHandler(TimeProvider clock)
    : IRequestHandler<RoutinesGetRoutinePreviewQuery, DateTimeOffset[]>
{
    public Task<DateTimeOffset[]> Handle(RoutinesGetRoutinePreviewQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Timeline.Preview(query.Request.Cron, query.Request.Zone, clock.GetUtcNow()));
    }
}
