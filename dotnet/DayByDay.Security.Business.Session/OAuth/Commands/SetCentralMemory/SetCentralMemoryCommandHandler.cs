using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Commands.SetCentralMemory;

internal sealed class SetCentralMemoryCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    ICurrentUser user
) : IRequestHandler<SetCentralMemoryCommand, bool>
{
    public async Task<bool> Handle(SetCentralMemoryCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var grant = await db
            .OAuthGrants.Where(row =>
                row.Id == command.ConnectionId && row.UserId == user.UserId && row.RevokedUtc == null
            )
            .SingleOrDefaultAsync(ct)
            ?? throw new ApiErrorException("oauth_connection_missing", 404);
        var now = clock.GetUtcNow();
        grant.CentralMemory = command.Confirmed;
        grant.CentralMemoryAskedUtc = now;
        OAuthAudit.Add(
            db,
            now,
            CentralMemory.Answered(command.Confirmed),
            grant.ClientId,
            grant.Id,
            user.UserId,
            CentralMemory.BySettings
        );
        await db.SaveChangesAsync(ct);
        return true;
    }
}
