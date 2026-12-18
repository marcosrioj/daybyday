using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.McpGrant;
using DayByDay.Security.Business.McpGrant.Abstractions;
using DayByDay.Security.Business.McpGrant.Commands.ConfigureMcpGrant;
using DayByDay.Security.Business.McpGrant.Queries.GetMcpGrant;
using MediatR;

namespace DayByDay.Security.Business.McpGrant.Service;

public sealed class McpGrantService(ISender sender) : IMcpGrantService
{
    public async Task<McpGrantDto> Get(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("McpGrant.Get");
        return await sender.Send(new McpGrantsGetMcpGrantQuery(), ct);
    }

    public async Task<string> Configure(McpGrantConfigureRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("McpGrant.Configure");
        return await sender.Send(new McpGrantsConfigureMcpGrantCommand { Request = request }, ct);
    }
}
