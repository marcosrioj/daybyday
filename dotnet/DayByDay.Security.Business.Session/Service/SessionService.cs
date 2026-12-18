using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Commands.AuthorizeGoogle;
using DayByDay.Security.Business.Session.Commands.ConnectGoogle;
using DayByDay.Security.Business.Session.Commands.DisconnectGoogle;
using DayByDay.Security.Business.Session.Queries.GetSession;
using MediatR;

namespace DayByDay.Security.Business.Session.Service;

public sealed class SessionService(ISender sender) : ISessionService
{
    public async Task<SessionDto> Get(string csrf, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Session.Get");
        return await sender.Send(new SessionsGetSessionQuery(csrf), ct);
    }

    public async Task<string> Begin(GoogleClientRequestDto client, string browser, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Google.Authorize");
        return await sender.Send(new AuthorizeGoogleCommand(client, browser), ct);
    }

    public async Task<bool> Complete(string browser, string state, string code, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Google.Connect");
        return await sender.Send(new ConnectGoogleCommand(browser, state, code), ct);
    }

    public async Task<bool> Disconnect(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Google.Disconnect");
        return await sender.Send(new DisconnectGoogleCommand(), ct);
    }
}
