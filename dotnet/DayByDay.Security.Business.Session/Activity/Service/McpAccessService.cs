using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Activity.Queries.GetMcpAccess;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Service;

internal sealed class McpAccessService(ISender sender) : IMcpAccessService
{
    public async Task<McpAccessDto> Status(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("McpAccess.Status");
        return await sender.Send(new GetMcpAccessQuery(), ct);
    }
}
