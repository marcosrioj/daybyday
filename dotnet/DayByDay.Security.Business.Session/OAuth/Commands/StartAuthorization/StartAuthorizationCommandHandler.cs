using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Commands.StartAuthorization;

internal sealed class StartAuthorizationCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    OAuthOptions options
) : IRequestHandler<StartAuthorizationCommand, string>
{
    public async Task<string> Handle(StartAuthorizationCommand command, CancellationToken ct)
    {
        if (!options.Enabled)
        {
            throw new ApiErrorException("oauth_disabled", 404);
        }
        var request = command.Request;
        await using var db = await factory.CreateDbContextAsync(ct);
        // Until the redirect URI is known to be the client's own, an error is shown here and never redirected.
        var client = string.IsNullOrEmpty(request.ClientId)
            ? null
            : await db.OAuthClients.Where(row => row.ClientId == request.ClientId).SingleOrDefaultAsync(ct);
        if (client == null)
        {
            throw new OAuthException("invalid_request", "The client is not registered.");
        }
        var registered = JsonSerializer.Deserialize<string[]>(client.RedirectUrisJson) ?? [];
        var redirect = request.RedirectUri;
        if (string.IsNullOrEmpty(redirect) && registered.Length == 1)
        {
            redirect = registered[0];
        }
        if (redirect == null || !registered.Contains(redirect, StringComparer.Ordinal))
        {
            throw new OAuthException("invalid_request", "The redirect URI does not match a registered one.");
        }

        string Fail(string error, string description) =>
            QueryHelpers.AddQueryString(
                redirect,
                new Dictionary<string, string?>
                {
                    ["error"] = error,
                    ["error_description"] = description,
                    ["state"] = request.State,
                    ["iss"] = options.Issuer,
                }
            );

        if (request.State is { Length: > 512 })
        {
            return Fail("invalid_request", "The state is too long.");
        }
        if (request.ResponseType != "code")
        {
            return Fail("unsupported_response_type", "Use response_type=code.");
        }
        if (request.CodeChallengeMethod != "S256" || !OAuthSecrets.ValidChallenge(request.CodeChallenge))
        {
            return Fail("invalid_request", "PKCE with the S256 method is required.");
        }
        // The resource names whose address the connection is for. A client that names none is served at the
        // owner's legacy address, and a resource that is none of ours is refused.
        if (request.Resource != null && !options.TryAddress(request.Resource, out _))
        {
            return Fail("invalid_target", "The resource is not served here.");
        }
        var scopes = OAuthSecrets.ParseScopes(request.Scope);
        if (scopes == null)
        {
            return Fail("invalid_scope", "The scope names a permission that does not exist.");
        }

        var now = clock.GetUtcNow();
        await db.OAuthRequests.Where(row => row.ExpiresUtc < now).ExecuteDeleteAsync(ct);
        if (await db.OAuthRequests.CountAsync(ct) >= OAuthOptions.MaxRequests)
        {
            return Fail("temporarily_unavailable", "Too many requests are waiting. Try again soon.");
        }
        var id = OAuthSecrets.Random();
        db.OAuthRequests.Add(
            new OAuthRequestEntry
            {
                Id = id,
                ClientId = client.ClientId,
                RedirectUri = redirect,
                Scopes = string.Join(' ', scopes),
                State = request.State,
                CodeChallenge = request.CodeChallenge!,
                Resource = request.Resource ?? options.Resource,
                ExpiresUtc = now.AddMinutes(OAuthOptions.RequestMinutes),
            }
        );
        await db.SaveChangesAsync(ct);
        return $"{options.AuthorizeBase}/#/settings/mcp/connect/{id}";
    }
}
