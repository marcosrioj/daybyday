using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Commands.DecideAuthorization;

internal sealed class DecideAuthorizationCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    OAuthOptions options,
    ICurrentUser user
) : IRequestHandler<DecideAuthorizationCommand, string>
{
    public async Task<string> Handle(DecideAuthorizationCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        var request = await db
            .OAuthRequests.Where(row => row.Id == command.Id && row.ExpiresUtc > now)
            .SingleOrDefaultAsync(ct);
        if (request == null)
        {
            throw new ApiErrorException("oauth_request_missing", 404);
        }
        // Only the user an address belongs to can open it, so a request made at another user's address stays
        // pending and cannot be approved from this account.
        if (!options.Belongs(request.Resource, user.UserId))
        {
            throw new ApiErrorException("oauth_address_mismatch", 403);
        }
        var decision = command.Decision;
        if (decision.Approve && !McpScopes.IsValid(decision.Scopes))
        {
            throw new ApiErrorException("invalid_scopes");
        }
        // Every new connection starts with the user's own answer. The request stays open, so they can still give it.
        if (decision is { Approve: true, CentralMemory: null })
        {
            throw new ApiErrorException("central_memory_required");
        }
        // A request is decided once. A second answer finds nothing.
        db.OAuthRequests.Remove(request);
        if (!decision.Approve)
        {
            OAuthAudit.Add(db, now, "denied", request.ClientId, null, user.UserId);
            await db.SaveChangesAsync(ct);
            return QueryHelpers.AddQueryString(
                request.RedirectUri,
                new Dictionary<string, string?>
                {
                    ["error"] = "access_denied",
                    ["error_description"] = "The request was declined.",
                    ["state"] = request.State,
                    ["iss"] = options.Issuer,
                }
            );
        }

        var grant = new OAuthGrantEntry
        {
            Id = Guid.NewGuid(),
            ClientId = request.ClientId,
            UserId = user.UserId,
            Scopes = string.Join(' ', decision.Scopes),
            Resource = options.ResourceFor(user.UserId),
            CreatedUtc = now,
            CentralMemory = decision.CentralMemory,
            CentralMemoryAskedUtc = now,
        };
        db.OAuthGrants.Add(grant);
        var code = OAuthSecrets.Random();
        db.OAuthCodes.Add(
            new OAuthCodeEntry
            {
                CodeHash = OAuthSecrets.Hash(code),
                GrantId = grant.Id,
                ClientId = request.ClientId,
                RedirectUri = request.RedirectUri,
                CodeChallenge = request.CodeChallenge,
                ExpiresUtc = now.AddSeconds(OAuthOptions.CodeSeconds),
            }
        );
        OAuthAudit.Add(db, now, "approved", request.ClientId, grant.Id, user.UserId);
        OAuthAudit.Add(
            db,
            now,
            CentralMemory.Answered(decision.CentralMemory == true),
            request.ClientId,
            grant.Id,
            user.UserId,
            CentralMemory.ByApproval
        );
        await db.SaveChangesAsync(ct);
        return QueryHelpers.AddQueryString(
            request.RedirectUri,
            new Dictionary<string, string?>
            {
                ["code"] = code,
                ["state"] = request.State,
                ["iss"] = options.Issuer,
            }
        );
    }
}
