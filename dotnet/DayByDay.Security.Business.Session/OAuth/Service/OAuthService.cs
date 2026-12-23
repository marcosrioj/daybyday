using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.OAuth;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Business.Session.OAuth.Commands.AnswerCentralMemory;
using DayByDay.Security.Business.Session.OAuth.Commands.AskCentralMemory;
using DayByDay.Security.Business.Session.OAuth.Commands.DecideAuthorization;
using DayByDay.Security.Business.Session.OAuth.Commands.ExchangeToken;
using DayByDay.Security.Business.Session.OAuth.Commands.RegisterClient;
using DayByDay.Security.Business.Session.OAuth.Commands.RevokeConnection;
using DayByDay.Security.Business.Session.OAuth.Commands.RevokeToken;
using DayByDay.Security.Business.Session.OAuth.Commands.SetCentralMemory;
using DayByDay.Security.Business.Session.OAuth.Commands.StartAuthorization;
using DayByDay.Security.Business.Session.OAuth.Queries.AuthenticateAccessToken;
using DayByDay.Security.Business.Session.OAuth.Queries.GetAuditLog;
using DayByDay.Security.Business.Session.OAuth.Queries.GetAuthorizationRequest;
using DayByDay.Security.Business.Session.OAuth.Queries.GetConnections;
using DayByDay.Security.Business.Session.OAuth.Queries.GetMetadata;
using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Service;

internal sealed class OAuthService(ISender sender) : IOAuthService
{
    public async Task<string> Metadata(Guid? address, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.Metadata");
        return await sender.Send(new GetMetadataQuery(address), ct);
    }

    public async Task<string> Register(OAuthRegistrationDto request, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.Register");
        return await sender.Send(new RegisterClientCommand(request), ct);
    }

    public async Task<string> Authorize(OAuthAuthorizeRequestDto request, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.Authorize");
        return await sender.Send(new StartAuthorizationCommand(request), ct);
    }

    public async Task<OAuthRequestDto> Request(string id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.Request");
        return await sender.Send(new GetAuthorizationRequestQuery(id), ct);
    }

    public async Task<string> Decide(string id, OAuthDecisionDto decision, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.Decide");
        return await sender.Send(new DecideAuthorizationCommand(id, decision), ct);
    }

    public async Task<string> Token(OAuthTokenRequestDto request, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.Token");
        return await sender.Send(new ExchangeTokenCommand(request), ct);
    }

    public async Task<bool> Revoke(string token, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.Revoke");
        return await sender.Send(new RevokeTokenCommand(token), ct);
    }

    public async Task<OAuthPrincipalDto?> Authenticate(string token, Guid address, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.Authenticate");
        return await sender.Send(new AuthenticateAccessTokenQuery(token, address), ct);
    }

    public async Task<OAuthConnectionPageDto> Connections(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.Connections");
        return await sender.Send(new GetConnectionsQuery(), ct);
    }

    public async Task<bool> Disconnect(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.Disconnect");
        return await sender.Send(new RevokeConnectionCommand(id), ct);
    }

    public async Task<OAuthAuditPageDto> Audit(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.Audit");
        return await sender.Send(new GetAuditLogQuery(), ct);
    }

    public async Task<bool> SetCentralMemory(Guid id, CentralMemoryRequestDto request, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.SetCentralMemory");
        return await sender.Send(new SetCentralMemoryCommand(id, request.Confirmed), ct);
    }

    public async Task<string?> AskCentralMemory(Guid id, bool form, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.AskCentralMemory");
        return await sender.Send(new AskCentralMemoryCommand(id, form), ct);
    }

    public async Task<bool> AnswerCentralMemory(Guid id, bool confirmed, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OAuth.AnswerCentralMemory");
        return await sender.Send(new AnswerCentralMemoryCommand(id, confirmed), ct);
    }
}
