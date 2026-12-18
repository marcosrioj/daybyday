using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.GoogleConnection;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Commands.AuthorizeGoogle;
using DayByDay.Planning.Business.TaskItem.Commands.ConnectGoogle;
using DayByDay.Planning.Business.TaskItem.Commands.DisconnectGoogle;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

public sealed class GoogleConnectionService(ISender sender) : IGoogleConnectionService
{
    public async Task<string> Authorize(GoogleAuthorizeRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("GoogleConnection.Authorize");
        return await sender.Send(new AuthorizeGoogleCommand(request), ct);
    }

    public async Task<bool> Connect(GoogleConnectRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("GoogleConnection.Connect");
        return await sender.Send(new ConnectGoogleCommand(request), ct);
    }

    public async Task<bool> Disconnect(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("GoogleConnection.Disconnect");
        return await sender.Send(new DisconnectGoogleCommand(), ct);
    }
}
