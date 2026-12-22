using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Commands.AuthorizeGoogle;
using DayByDay.Security.Business.Session.Commands.ConnectGoogle;
using DayByDay.Security.Business.Session.Commands.DisconnectGoogle;
using DayByDay.Security.Business.Session.Queries.GetSession;
using MediatR;

namespace DayByDay.Security.Business.Session.Service;

public sealed class SessionService(ISender sender, SignedInUser signedIn) : ISessionService
{
    public Guid? SignedInUserId => signedIn.UserId;

    public async Task<SessionDto> Get(string csrf, DateTimeOffset? expiresUtc, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Session.Get");
        return await sender.Send(new SessionsGetSessionQuery(csrf, expiresUtc), ct);
    }

    public async Task<string> Begin(
        GoogleConnectRequestDto request,
        string browser,
        string origin,
        GooglePurpose purpose,
        string? returnTo,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Google.Authorize");
        return await sender.Send(new AuthorizeGoogleCommand(request, browser, origin, purpose, returnTo), ct);
    }

    public async Task<string> Complete(
        string browser,
        string origin,
        string state,
        string code,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Google.Connect");
        return await sender.Send(new ConnectGoogleCommand(browser, origin, state, code), ct);
    }

    public async Task<bool> Disconnect(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Google.Disconnect");
        return await sender.Send(new DisconnectGoogleCommand(), ct);
    }
}
