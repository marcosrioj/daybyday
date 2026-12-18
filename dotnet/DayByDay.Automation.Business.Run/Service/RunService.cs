using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Business.Run.Commands.ApproveRun;
using DayByDay.Automation.Business.Run.Commands.CancelRun;
using DayByDay.Automation.Business.Run.Commands.RejectRun;
using DayByDay.Automation.Business.Run.Commands.RequestRun;
using DayByDay.Automation.Business.Run.Queries.GetRunList;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Automation.Dtos.Run;
using MediatR;

namespace DayByDay.Automation.Business.Run.Service;

public sealed class RunService(ISender sender) : IRunService
{
    public async Task<RunDto[]> GetAll(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Run.GetAll");
        return await sender.Send(new RunsGetRunListQuery(), ct);
    }

    public async Task<Guid> Request(Guid routineId, RunRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Run.Request");
        return await sender.Send(new RunsRequestRunCommand { RoutineId = routineId, Request = request }, ct);
    }

    public async Task<bool> Approve(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Run.Approve");
        return await sender.Send(new RunsApproveRunCommand { Id = id }, ct);
    }

    public async Task<bool> Cancel(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Run.Cancel");
        return await sender.Send(new RunsCancelRunCommand { Id = id }, ct);
    }

    public async Task<bool> Reject(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Run.Reject");
        return await sender.Send(new RunsRejectRunCommand { Id = id }, ct);
    }
}
