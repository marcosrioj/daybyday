using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Activity.Commands.AbandonIdempotencyKey;
using DayByDay.Security.Business.Session.Activity.Commands.CompleteIdempotencyKey;
using DayByDay.Security.Business.Session.Activity.Commands.ReserveIdempotencyKey;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Service;

internal sealed class McpIdempotencyService(ISender sender) : IMcpIdempotencyService
{
    public async Task<string?> Reserve(string key, string action, string hash, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("McpIdempotency.Reserve");
        return await sender.Send(new ReserveIdempotencyKeyCommand(key, action, hash), ct);
    }

    public async Task<bool> Complete(string key, string reply, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("McpIdempotency.Complete");
        return await sender.Send(new CompleteIdempotencyKeyCommand(key, reply), ct);
    }

    public async Task<bool> Abandon(string key, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("McpIdempotency.Abandon");
        return await sender.Send(new AbandonIdempotencyKeyCommand(key), ct);
    }
}
