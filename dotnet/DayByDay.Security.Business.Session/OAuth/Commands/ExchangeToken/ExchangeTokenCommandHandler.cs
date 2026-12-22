using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Commands.ExchangeToken;

internal sealed class ExchangeTokenCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    OAuthOptions options
) : IRequestHandler<ExchangeTokenCommand, string>
{
    public async Task<string> Handle(ExchangeTokenCommand command, CancellationToken ct)
    {
        if (!options.Enabled)
        {
            throw new ApiErrorException("oauth_disabled", 404);
        }
        var request = command.Request;
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();
        // A client the server never issued cannot ask for anything.
        if (
            string.IsNullOrEmpty(request.ClientId)
            || !await db.OAuthClients.AnyAsync(row => row.ClientId == request.ClientId, ct)
        )
        {
            throw new OAuthException("invalid_client", "The client is not registered.", 401);
        }
        if (request.Resource != null && !options.TryAddress(request.Resource, out _))
        {
            throw new OAuthException("invalid_target", "The resource is not served here.");
        }

        // Expired codes and tokens are removed as they are noticed.
        await db.OAuthCodes.Where(row => row.ExpiresUtc < now.AddDays(-1)).ExecuteDeleteAsync(ct);
        await db.OAuthTokens.Where(row => row.ExpiresUtc < now.AddDays(-1)).ExecuteDeleteAsync(ct);

        return request.GrantType switch
        {
            "authorization_code" => await FromCode(db, request, now, ct),
            "refresh_token" => await FromRefresh(db, request, now, ct),
            _ => throw new OAuthException(
                "unsupported_grant_type",
                "Use authorization_code or refresh_token."
            ),
        };
    }

    private async Task<string> FromCode(
        SecurityDbContext db,
        Models.Security.Dtos.OAuth.OAuthTokenRequestDto request,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        const string invalid = "The authorization code is not valid.";
        if (string.IsNullOrEmpty(request.Code) || !OAuthSecrets.ValidVerifier(request.CodeVerifier))
        {
            throw new OAuthException("invalid_request", "Send the code and the PKCE code_verifier.");
        }
        var hash = OAuthSecrets.Hash(request.Code);
        var code = await db.OAuthCodes.Where(row => row.CodeHash == hash).SingleOrDefaultAsync(ct);
        if (code == null || code.ClientId != request.ClientId)
        {
            throw new OAuthException("invalid_grant", invalid);
        }
        if (code.UsedUtc != null)
        {
            // A code that comes back is stolen or replayed. Everything it opened is closed.
            await Close(db, code.GrantId, "code_reused", now, ct);
            throw new OAuthException("invalid_grant", invalid);
        }
        var grant = await db.OAuthGrants.Where(row => row.Id == code.GrantId).SingleOrDefaultAsync(ct);
        if (
            grant == null
            || grant.RevokedUtc != null
            || code.ExpiresUtc < now
            || code.RedirectUri != (request.RedirectUri ?? code.RedirectUri)
            || !OAuthSecrets.Matches(request.CodeVerifier!, code.CodeChallenge)
        )
        {
            throw new OAuthException("invalid_grant", invalid);
        }
        // A resource named here must be the address the user approved, never another user's.
        if (request.Resource != null && request.Resource != grant.Resource)
        {
            throw new OAuthException("invalid_target", "The resource is not the one that was approved.");
        }
        // Only one request can mark the code used. The other finds no row to update.
        var claimed = await db
            .OAuthCodes.Where(row => row.CodeHash == hash && row.UsedUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.UsedUtc, now), ct);
        if (claimed != 1)
        {
            await Close(db, code.GrantId, "code_reused", now, ct);
            throw new OAuthException("invalid_grant", invalid);
        }
        return await Issue(db, grant, grant.Scopes, "token_issued", now, ct);
    }

    private async Task<string> FromRefresh(
        SecurityDbContext db,
        Models.Security.Dtos.OAuth.OAuthTokenRequestDto request,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        const string invalid = "The refresh token is not valid.";
        if (string.IsNullOrEmpty(request.RefreshToken))
        {
            throw new OAuthException("invalid_request", "Send the refresh_token.");
        }
        var hash = OAuthSecrets.Hash(request.RefreshToken);
        var token = await db
            .OAuthTokens.Where(row => row.TokenHash == hash && row.Kind == "refresh")
            .SingleOrDefaultAsync(ct);
        var grant =
            token == null
                ? null
                : await db.OAuthGrants.Where(row => row.Id == token.GrantId).SingleOrDefaultAsync(ct);
        if (token == null || grant == null || grant.ClientId != request.ClientId)
        {
            throw new OAuthException("invalid_grant", invalid);
        }
        if (token.UsedUtc != null)
        {
            // A rotated refresh token that comes back means two parties hold it. The connection is closed.
            await Close(db, grant.Id, "refresh_reused", now, ct);
            throw new OAuthException("invalid_grant", invalid);
        }
        if (grant.RevokedUtc != null || token.ExpiresUtc < now)
        {
            throw new OAuthException("invalid_grant", invalid);
        }
        if (request.Resource != null && request.Resource != grant.Resource)
        {
            throw new OAuthException("invalid_target", "The resource is not the one that was approved.");
        }
        var scopes = OAuthSecrets.SplitScopes(grant.Scopes);
        var wanted = request.Scope == null ? scopes : OAuthSecrets.SplitScopes(request.Scope);
        if (wanted.Length == 0 || wanted.Any(scope => !scopes.Contains(scope)))
        {
            throw new OAuthException("invalid_scope", "The scope exceeds what was approved.");
        }
        var claimed = await db
            .OAuthTokens.Where(row => row.TokenHash == hash && row.UsedUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.UsedUtc, now), ct);
        if (claimed != 1)
        {
            await Close(db, grant.Id, "refresh_reused", now, ct);
            throw new OAuthException("invalid_grant", invalid);
        }
        return await Issue(db, grant, string.Join(' ', wanted), "token_refreshed", now, ct);
    }

    private async Task<string> Issue(
        SecurityDbContext db,
        OAuthGrantEntry grant,
        string scope,
        string name,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var access = OAuthSecrets.Random();
        var refresh = OAuthSecrets.Random();
        db.OAuthTokens.Add(
            new OAuthTokenEntry
            {
                TokenHash = OAuthSecrets.Hash(access),
                Kind = "access",
                GrantId = grant.Id,
                Scopes = scope,
                ExpiresUtc = now.AddMinutes(OAuthOptions.AccessMinutes),
            }
        );
        db.OAuthTokens.Add(
            new OAuthTokenEntry
            {
                TokenHash = OAuthSecrets.Hash(refresh),
                Kind = "refresh",
                GrantId = grant.Id,
                Scopes = grant.Scopes,
                ExpiresUtc = now.AddDays(OAuthOptions.RefreshDays),
            }
        );
        await db
            .OAuthGrants.Where(row => row.Id == grant.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.LastUsedUtc, now), ct);
        await db
            .OAuthClients.Where(row => row.ClientId == grant.ClientId)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.LastUsedUtc, now), ct);
        OAuthAudit.Add(db, now, name, grant.ClientId, grant.Id, grant.UserId);
        await db.SaveChangesAsync(ct);
        return JsonSerializer.Serialize(
            new Dictionary<string, object>
            {
                ["access_token"] = access,
                ["token_type"] = "Bearer",
                ["expires_in"] = OAuthOptions.AccessMinutes * 60,
                ["refresh_token"] = refresh,
                ["scope"] = scope,
            }
        );
    }

    // Closes a connection after a replay: it is revoked, its tokens are deleted and the event is recorded.
    private static async Task Close(
        SecurityDbContext db,
        Guid grantId,
        string reason,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var grant = await db.OAuthGrants.AsNoTracking().SingleOrDefaultAsync(row => row.Id == grantId, ct);
        await db
            .OAuthGrants.Where(row => row.Id == grantId && row.RevokedUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.RevokedUtc, now), ct);
        await db.OAuthTokens.Where(row => row.GrantId == grantId).ExecuteDeleteAsync(ct);
        OAuthAudit.Add(db, now, reason, grant?.ClientId, grantId, grant?.UserId);
        await db.SaveChangesAsync(ct);
    }
}
