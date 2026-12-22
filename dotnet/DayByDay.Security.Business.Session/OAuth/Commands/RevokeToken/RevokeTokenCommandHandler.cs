using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Commands.RevokeToken;

// RFC 7009: the answer is the same whether or not the token existed.
internal sealed class RevokeTokenCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock
) : IRequestHandler<RevokeTokenCommand, bool>
{
    public async Task<bool> Handle(RevokeTokenCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var hash = OAuthSecrets.Hash(command.Token);
        var token = await db.OAuthTokens.Where(row => row.TokenHash == hash).SingleOrDefaultAsync(ct);
        if (token == null)
        {
            return true;
        }
        var now = clock.GetUtcNow();
        var grant = await db.OAuthGrants.Where(row => row.Id == token.GrantId).SingleAsync(ct);
        if (token.Kind == "refresh")
        {
            // Revoking the refresh token ends the whole connection.
            grant.RevokedUtc ??= now;
            await db.OAuthTokens.Where(row => row.GrantId == grant.Id).ExecuteDeleteAsync(ct);
        }
        else
        {
            db.OAuthTokens.Remove(token);
        }
        OAuthAudit.Add(db, now, "token_revoked", grant.ClientId, grant.Id, grant.UserId, token.Kind);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
