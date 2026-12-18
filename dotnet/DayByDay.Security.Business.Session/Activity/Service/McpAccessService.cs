using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Activity.Commands.IssueMcpKey;
using DayByDay.Security.Business.Session.Activity.Commands.RevokeMcpKey;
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

    public async Task<string> Issue(McpAccessRequestDto request, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("McpAccess.Issue");
        return await sender.Send(new IssueMcpKeyCommand(request), ct);
    }

    public async Task<bool> Revoke(string expectedKeyId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("McpAccess.Revoke");
        return await sender.Send(new RevokeMcpKeyCommand(expectedKeyId), ct);
    }
}
