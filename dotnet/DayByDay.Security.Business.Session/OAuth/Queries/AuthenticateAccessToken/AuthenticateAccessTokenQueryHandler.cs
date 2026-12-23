using DayByDay.Models.Security.Dtos.OAuth;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Queries.AuthenticateAccessToken;

internal sealed class AuthenticateAccessTokenQueryHandler(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    OAuthOptions options
) : IRequestHandler<AuthenticateAccessTokenQuery, OAuthPrincipalDto?>
{
    public async Task<OAuthPrincipalDto?> Handle(AuthenticateAccessTokenQuery query, CancellationToken ct)
    {
        if (!options.Enabled)
        {
            return null;
        }
        // A connection works only at its own user's address.
        var user = query.Address;
        var resource = options.ResourceFor(user);
        var hash = OAuthSecrets.Hash(query.Token);
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        // A token counts only for the resource it was issued for, while its connection is open and before it expires.
        var rows = await db
            .OAuthTokens.AsNoTracking()
            .Where(token => token.TokenHash == hash && token.Kind == "access" && token.ExpiresUtc > now)
            .Join(
                db.OAuthGrants,
                token => token.GrantId,
                grant => grant.Id,
                (token, grant) => new { token, grant }
            )
            .Where(pair =>
                pair.grant.RevokedUtc == null
                && pair.grant.UserId == user
                && pair.grant.Resource == resource
                // A disabled user's tokens stop working even if a grant row was left behind.
                && db.Users.Any(person => person.Id == user && person.DisabledUtc == null)
            )
            .OrderBy(pair => pair.token.TokenHash)
            .Select(pair => new
            {
                pair.grant.Id,
                pair.grant.UserId,
                pair.grant.ClientId,
                ClientName = db
                    .OAuthClients.Where(client => client.ClientId == pair.grant.ClientId)
                    .Select(client => client.Name)
                    .FirstOrDefault(),
                pair.token.Scopes,
                pair.grant.CentralMemory,
            })
            .Take(1)
            .ToListAsync(ct);
        return rows.SingleOrDefault() is { } row
            ? new OAuthPrincipalDto(
                row.UserId,
                row.Id,
                row.ClientId,
                row.ClientName ?? "Unnamed client",
                OAuthSecrets.SplitScopes(row.Scopes),
                row.CentralMemory
            )
            : null;
    }
}
