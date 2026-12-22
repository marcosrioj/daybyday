using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Commands.RegisterClient;

internal sealed class RegisterClientCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    OAuthOptions options
) : IRequestHandler<RegisterClientCommand, string>
{
    public async Task<string> Handle(RegisterClientCommand command, CancellationToken ct)
    {
        if (!options.Enabled)
        {
            throw new ApiErrorException("oauth_disabled", 404);
        }
        var request = command.Request;
        var uris = request.RedirectUris;
        if (
            uris is not { Length: > 0 and <= 5 }
            || uris.Any(uri => !OAuthSecrets.ValidRedirect(uri))
            || uris.Distinct(StringComparer.Ordinal).Count() != uris.Length
        )
        {
            throw new OAuthException(
                "invalid_redirect_uri",
                "Use one to five https or loopback redirect URIs."
            );
        }
        if (request.TokenEndpointAuthMethod is not (null or "none"))
        {
            throw new OAuthException(
                "invalid_client_metadata",
                "Only public clients (method none) are supported."
            );
        }
        string[] grants = ["authorization_code", "refresh_token"];
        if (request.GrantTypes?.Any(grant => !grants.Contains(grant)) == true)
        {
            throw new OAuthException(
                "invalid_client_metadata",
                "Use the authorization_code and refresh_token grants."
            );
        }
        if (request.ResponseTypes?.Any(type => type != "code") == true)
        {
            throw new OAuthException("invalid_client_metadata", "Use the code response type.");
        }
        var name = request.ClientName?.Trim() ?? "";
        if (name.Length == 0)
        {
            name = "Unnamed client";
        }
        if (name.Length > 80 || name.Any(char.IsControl))
        {
            throw new OAuthException(
                "invalid_client_metadata",
                "Use a client name of up to 80 visible characters."
            );
        }

        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        // A client nobody approved is removed after a week, and so is old audit history.
        await db
            .OAuthClients.Where(client =>
                client.CreatedUtc < now.AddDays(-7)
                && !db.OAuthGrants.Any(grant => grant.ClientId == client.ClientId)
            )
            .ExecuteDeleteAsync(ct);
        await db.OAuthAudit.Where(entry => entry.TimeUtc < now.AddDays(-180)).ExecuteDeleteAsync(ct);
        var pending = await db.OAuthClients.CountAsync(
            client => !db.OAuthGrants.Any(grant => grant.ClientId == client.ClientId),
            ct
        );
        if (pending >= OAuthOptions.MaxPendingClients)
        {
            throw new OAuthException("invalid_client_metadata", "Too many clients are waiting for approval.");
        }
        var id = OAuthSecrets.ClientId();
        db.OAuthClients.Add(
            new OAuthClientEntry
            {
                Id = Guid.NewGuid(),
                ClientId = id,
                Name = name,
                RedirectUrisJson = JsonSerializer.Serialize(uris),
                CreatedUtc = now,
            }
        );
        OAuthAudit.Add(db, now, "client_registered", id, null, null);
        await db.SaveChangesAsync(ct);
        return JsonSerializer.Serialize(
            new Dictionary<string, object>
            {
                ["client_id"] = id,
                ["client_id_issued_at"] = now.ToUnixTimeSeconds(),
                ["client_name"] = name,
                ["redirect_uris"] = uris,
                ["token_endpoint_auth_method"] = "none",
                ["grant_types"] = grants,
                ["response_types"] = new[] { "code" },
            }
        );
    }
}
