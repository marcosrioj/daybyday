using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Activity.Commands.SaveMcpSettings;
using DayByDay.Security.Business.Session.Activity.Queries.GetMcpAccess;
using DayByDay.Security.Business.Session.Activity.Queries.GetMcpSettings;
using DayByDay.Security.Business.Session.Activity.Queries.HasReadMemory;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Service;

internal sealed class McpAccessService(ISender sender) : IMcpAccessService
{
    public async Task<McpAccessDto> Status(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("McpAccess.Status");
        return await sender.Send(new GetMcpAccessQuery(), ct);
    }

    public async Task<McpSettingsDto> Settings(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("McpAccess.Settings");
        return await sender.Send(new GetMcpSettingsQuery(), ct);
    }

    public async Task<bool> SaveSettings(McpSettingsDto settings, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("McpAccess.SaveSettings");
        return await sender.Send(new SaveMcpSettingsCommand(settings), ct);
    }

    public async Task<bool> HasReadMemory(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("McpAccess.HasReadMemory");
        return await sender.Send(new HasReadMemoryQuery(), ct);
    }
}
