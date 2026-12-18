using DayByDay.Automation.Business.Routine.Abstractions;
using DayByDay.Automation.Business.Routine.Commands.CreateRoutine;
using DayByDay.Automation.Business.Routine.Commands.UpdateRoutine;
using DayByDay.Automation.Business.Routine.Queries.GetRoutineList;
using DayByDay.Automation.Business.Routine.Queries.GetRoutinePreview;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Automation.Dtos.Routine;
using MediatR;

namespace DayByDay.Automation.Business.Routine.Service;

public sealed class RoutineService(ISender sender) : IRoutineService
{
    public async Task<RoutineDto[]> GetAll(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Routine.GetAll");
        return await sender.Send(new RoutinesGetRoutineListQuery(), ct);
    }

    public async Task<DateTimeOffset[]> Preview(RoutinePreviewRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Routine.Preview");
        return await sender.Send(new RoutinesGetRoutinePreviewQuery { Request = request }, ct);
    }

    public async Task<Guid> Create(RoutineCreateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Routine.Create");
        return await sender.Send(new RoutinesCreateRoutineCommand { Request = request }, ct);
    }

    public async Task<Guid> Update(Guid id, RoutineUpdateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Routine.Update");
        return await sender.Send(new RoutinesUpdateRoutineCommand { Id = id, Request = request }, ct);
    }
}
