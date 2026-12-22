using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Dtos.OAuth;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Queries.GetAuthorizationRequest;

internal sealed class GetAuthorizationRequestQueryHandler(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    OAuthOptions options,
    ICurrentUser user
) : IRequestHandler<GetAuthorizationRequestQuery, OAuthRequestDto>
{
    public async Task<OAuthRequestDto> Handle(GetAuthorizationRequestQuery query, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await db
            .OAuthRequests.AsNoTracking()
            .Where(row => row.Id == query.Id && row.ExpiresUtc > now)
            .OrderBy(row => row.Id)
            .Select(row => new
            {
                row.Id,
                row.ClientId,
                row.RedirectUri,
                row.Scopes,
                row.ExpiresUtc,
                row.Resource,
            })
            .Take(1)
            .ToListAsync(ct);
        var request = rows.SingleOrDefault() ?? throw new ApiErrorException("oauth_request_missing", 404);
        if (!OAuthAddress.Belongs(options, request.Resource, user.UserId))
        {
            throw new ApiErrorException("oauth_address_mismatch", 403);
        }
        var names = await db
            .OAuthClients.AsNoTracking()
            .Where(row => row.ClientId == request.ClientId)
            .OrderBy(row => row.ClientId)
            .Select(row => row.Name)
            .Take(1)
            .ToListAsync(ct);
        // The owner decides by the client's name and where the code would go, so show the host of the redirect.
        var host = new Uri(request.RedirectUri).Authority;
        return new OAuthRequestDto(
            request.Id,
            names.SingleOrDefault() ?? "Unknown client",
            host.Length == 0 ? new Uri(request.RedirectUri).Scheme : host,
            OAuthSecrets.SplitScopes(request.Scopes),
            OAuthSecrets.AllScopes,
            request.ExpiresUtc
        );
    }
}
