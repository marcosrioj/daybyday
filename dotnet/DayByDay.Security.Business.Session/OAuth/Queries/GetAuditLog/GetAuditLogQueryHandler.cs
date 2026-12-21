using DayByDay.Models.Security.Dtos.OAuth;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Queries.GetAuditLog;

internal sealed class GetAuditLogQueryHandler(IDbContextFactory<SecurityDbContext> factory, ICurrentUser user)
    : IRequestHandler<GetAuditLogQuery, OAuthAuditPageDto>
{
    public async Task<OAuthAuditPageDto> Handle(GetAuditLogQuery query, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var owner = UserRoles.IsOwner(user.UserId);
        var rows = await db
            .OAuthAudit.AsNoTracking()
            // The owner reads the whole installation's log. A member reads only what happened to their own connections.
            .Where(row =>
                owner
                || row.GrantId != null
                    && db.OAuthGrants.Any(grant => grant.Id == row.GrantId && grant.UserId == user.UserId)
            )
            .OrderByDescending(row => row.TimeUtc)
            .ThenByDescending(row => row.Id)
            .Select(row => new
            {
                row.TimeUtc,
                row.Event,
                row.ClientId,
                row.Detail,
            })
            .Take(100)
            .ToListAsync(ct);
        var ids = rows.Select(row => row.ClientId).OfType<string>().Distinct().ToArray();
        var names = await db
            .OAuthClients.AsNoTracking()
            .Where(row => ids.Contains(row.ClientId))
            .OrderBy(row => row.ClientId)
            .Select(row => new { row.ClientId, row.Name })
            .Take(100)
            .ToDictionaryAsync(row => row.ClientId, row => row.Name, ct);
        return new OAuthAuditPageDto([
            .. rows.Select(row => new OAuthAuditDto(
                row.TimeUtc,
                row.Event,
                row.ClientId == null ? "" : names.GetValueOrDefault(row.ClientId, "Removed client"),
                row.Detail
            )),
        ]);
    }
}
