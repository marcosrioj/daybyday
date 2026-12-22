using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.Admin;
using DayByDay.Security.Business.Session.Admin.Abstractions;
using DayByDay.Security.Business.Session.Admin.Commands.MoveStorage;
using DayByDay.Security.Business.Session.Admin.Commands.ResetVariable;
using DayByDay.Security.Business.Session.Admin.Commands.SetVariable;
using DayByDay.Security.Business.Session.Admin.Commands.SweepStorage;
using DayByDay.Security.Business.Session.Admin.Queries.GetAdminOverview;
using DayByDay.Security.Business.Session.Admin.Queries.GetStorage;
using DayByDay.Security.Business.Session.Admin.Queries.GetVariables;
using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Service;

internal sealed class AdminService(ISender sender) : IAdminService
{
    public async Task<AdminOverviewDto> Overview(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Admin.Overview");
        return await sender.Send(new GetAdminOverviewQuery(), ct);
    }

    public async Task<VariablePageDto> Variables(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Admin.Variables");
        return await sender.Send(new GetVariablesQuery(), ct);
    }

    public async Task<bool> SetVariable(string name, string value, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Admin.SetVariable");
        return await sender.Send(new SetVariableCommand(name, value), ct);
    }

    public async Task<bool> ResetVariable(string name, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Admin.ResetVariable");
        return await sender.Send(new ResetVariableCommand(name), ct);
    }

    public async Task<StorageDto> Storage(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Admin.Storage");
        return await sender.Send(new GetStorageQuery(), ct);
    }

    public async Task<bool> MoveStorage(string area, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Admin.MoveStorage");
        return await sender.Send(new MoveStorageCommand(area), ct);
    }

    public async Task<bool> SweepStorage(string area, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Admin.SweepStorage");
        return await sender.Send(new SweepStorageCommand(area), ct);
    }
}
