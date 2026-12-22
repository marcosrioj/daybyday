using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Integrations;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.Integrations.Commands.BeginConsent;
using DayByDay.Security.Business.Session.Integrations.Commands.CompleteConsent;
using DayByDay.Security.Business.Session.Queries.GetSession;
using DayByDay.Security.Business.Session.Users;
using MediatR;

namespace DayByDay.Security.Business.Session.Service;

public sealed class SessionService(ISender sender, ActingUser acting) : ISessionService
{
    public async Task<SessionDto> Get(string csrf, DateTimeOffset? expiresUtc, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Session.Get");
        return await sender.Send(new SessionsGetSessionQuery(csrf, expiresUtc), ct);
    }

    public async Task<string> SignIn(
        LoginRequestDto login,
        string browser,
        string origin,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Session.SignIn");
        return await sender.Send(
            new BeginConsentCommand(login.Provider, ConsentPurpose.SignIn, browser, origin, login.ReturnTo),
            ct
        );
    }

    public async Task<ConsentResult> Complete(
        string provider,
        string browser,
        string origin,
        string state,
        string code,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Session.Complete");
        var destination = await sender.Send(
            new CompleteConsentCommand(provider, browser, origin, state, code),
            ct
        );
        return new(destination, acting.Id);
    }
}
