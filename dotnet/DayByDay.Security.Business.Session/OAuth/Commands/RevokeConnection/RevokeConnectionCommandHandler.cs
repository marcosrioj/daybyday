using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Commands.RevokeConnection;

internal sealed class RevokeConnectionCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    ICurrentUser user
) : IRequestHandler<RevokeConnectionCommand, bool>
{
    public async Task<bool> Handle(RevokeConnectionCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var grant = await db
            .OAuthGrants.Where(row =>
                row.Id == command.Id && row.UserId == user.UserId && row.RevokedUtc == null
            )
            .SingleOrDefaultAsync(ct);
        if (grant == null)
        {
            throw new ApiErrorException("oauth_connection_missing", 404);
        }
        var now = clock.GetUtcNow();
        grant.RevokedUtc = now;
        await db.OAuthTokens.Where(row => row.GrantId == grant.Id).ExecuteDeleteAsync(ct);
        await db.OAuthCodes.Where(row => row.GrantId == grant.Id).ExecuteDeleteAsync(ct);
        OAuthAudit.Add(db, now, "revoked", grant.ClientId, grant.Id, user.UserId, "user");
        await db.SaveChangesAsync(ct);
        return true;
    }
}
