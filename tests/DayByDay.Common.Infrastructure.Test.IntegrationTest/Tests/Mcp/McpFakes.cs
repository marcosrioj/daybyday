using System.Security.Cryptography;
using DayByDay.Api.Mcp;
using DayByDay.Models.Security.Dtos.OAuth;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Builder;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

// The access tokens of one synthetic user's assistant. The real authorization server has tests of its own.
internal sealed class FakeOAuth : IOAuthService
{
    private readonly Dictionary<string, OAuthPrincipalDto> tokens = [];

    public Guid User { get; } = Guid.NewGuid();

    // Replaces the assistant's token, so the one before stops working.
    public string Issue(params string[] scopes)
    {
        tokens.Clear();
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        tokens[token] = new(User, Guid.NewGuid(), "fixture-client", "Muse", scopes);
        return token;
    }

    public void RevokeAll() => tokens.Clear();

    public Task<OAuthPrincipalDto?> Authenticate(string token, Guid address, CancellationToken ct) =>
        Task.FromResult(address == User ? tokens.GetValueOrDefault(token) : null);

    public Task<string> Metadata(Guid? address, CancellationToken ct) => throw new NotSupportedException();

    public Task<string> Register(OAuthRegistrationDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> Authorize(OAuthAuthorizeRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<OAuthRequestDto> Request(string id, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> Decide(string id, OAuthDecisionDto decision, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> Token(OAuthTokenRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<bool> Revoke(string token, CancellationToken ct) => throw new NotSupportedException();

    public Task<OAuthConnectionPageDto> Connections(CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<bool> Disconnect(Guid id, CancellationToken ct) => throw new NotSupportedException();

    public Task<OAuthAuditPageDto> Audit(CancellationToken ct) => throw new NotSupportedException();
}

internal static class McpHost
{
    // The MCP endpoint as the host serves it at the address of this user.
    public static void MapMcpFor(this WebApplication app, Guid user)
    {
        app.Use(
            async (context, next) =>
            {
                context.Items[McpAddress.ItemKey] = user;
                await McpAccess.Validate(context.Request, context.RequestAborted);
                await next(context);
            }
        );
        app.MapMcp(McpAccess.Path);
    }
}
