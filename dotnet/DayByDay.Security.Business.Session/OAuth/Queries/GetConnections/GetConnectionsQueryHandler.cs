using DayByDay.Models.Security.Dtos.OAuth;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Queries.GetConnections;

internal sealed class GetConnectionsQueryHandler(
    IDbContextFactory<SecurityDbContext> factory,
    ICurrentUser user
) : IRequestHandler<GetConnectionsQuery, OAuthConnectionPageDto>
{
    public async Task<OAuthConnectionPageDto> Handle(GetConnectionsQuery query, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var grants = await db
            .OAuthGrants.AsNoTracking()
            .Where(row => row.UserId == user.UserId && row.RevokedUtc == null)
            .OrderByDescending(row => row.CreatedUtc)
            .Select(row => new
            {
                row.Id,
                row.ClientId,
                row.Scopes,
                row.CreatedUtc,
                row.LastUsedUtc,
                row.CentralMemory,
                row.CentralMemoryAskedUtc,
            })
            .Take(100)
            .ToListAsync(ct);
        var ids = grants.Select(grant => grant.ClientId).Distinct().ToArray();
        var names = await db
            .OAuthClients.AsNoTracking()
            .Where(row => ids.Contains(row.ClientId))
            .OrderBy(row => row.ClientId)
            .Select(row => new { row.ClientId, row.Name })
            .Take(100)
            .ToDictionaryAsync(row => row.ClientId, row => row.Name, ct);
        return new OAuthConnectionPageDto([
            .. grants.Select(grant => new OAuthConnectionDto(
                grant.Id,
                names.GetValueOrDefault(grant.ClientId, "Unknown client"),
                OAuthSecrets.SplitScopes(grant.Scopes),
                grant.CreatedUtc,
                grant.LastUsedUtc,
                grant.CentralMemory,
                grant.CentralMemoryAskedUtc
            )),
        ]);
    }
}
