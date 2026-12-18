using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Commands.ChangeSession;
using DayByDay.Security.Business.Session.Commands.LockSession;
using DayByDay.Security.Business.Session.Commands.RegisterActivity;
using DayByDay.Security.Business.Session.Commands.SetupSession;
using DayByDay.Security.Business.Session.Commands.UnlockSession;
using DayByDay.Security.Business.Session.Queries.GetSession;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Service;

public sealed class SessionService(ISender sender) : ISessionService
{
    public async Task<SessionDto> Get(string? sessionToken, string csrf, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Session.Get");
        return await sender.Send(
            new SessionsGetSessionQuery { SessionToken = sessionToken, Csrf = csrf },
            ct
        );
    }

    public async Task<(string SessionToken, string McpKey)> Setup(
        SessionSetupRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Session.Setup");
        var key = Crypto.Token();
        var session = await sender.Send(
            new SessionsSetupSessionCommand { Request = request, InitialMcpKeyHash = Crypto.Digest(key) },
            ct
        );
        return (session, key);
    }

    public async Task<string> Unlock(SessionUnlockRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Session.Unlock");
        return await sender.Send(new SessionsUnlockSessionCommand { Request = request }, ct);
    }

    public async Task<bool> Change(SessionChangeRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Session.Change");
        return await sender.Send(new SessionsChangeSessionCommand { Request = request }, ct);
    }

    public async Task<bool> Lock(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Session.Lock");
        return await sender.Send(new SessionsLockSessionCommand(), ct);
    }

    public async Task<bool> Activity(string? sessionToken, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Session.Activity");
        return await sender.Send(new SessionsRegisterActivityCommand { SessionToken = sessionToken }, ct);
    }
}
