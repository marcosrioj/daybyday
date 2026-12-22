using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users;

// Removes a user's activity, OAuth connections, tokens, connected accounts, stored documents and MCP idempotency
// keys. Their account and identities are deleted last by the caller.
internal sealed class UserEraser(IDbContextFactory<SecurityDbContext> factory) : IUserDataEraser
{
    public string Module => "security";

    public async Task Erase(Guid userId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.UserScope = userId;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Activity.Where(row => row.InteractionId != null).ExecuteDeleteAsync(ct);
        await db.Activity.ExecuteDeleteAsync(ct);
        var grants = db.OAuthGrants.Where(grant => grant.UserId == userId).Select(grant => grant.Id);
        await db.OAuthTokens.Where(row => grants.Contains(row.GrantId)).ExecuteDeleteAsync(ct);
        await db.OAuthCodes.Where(row => grants.Contains(row.GrantId)).ExecuteDeleteAsync(ct);
        await db.OAuthGrants.Where(grant => grant.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Integrations.Where(row => row.UserId == userId).ExecuteDeleteAsync(ct);
        await db.UserDocuments.Where(row => row.UserId == userId).ExecuteDeleteAsync(ct);
        await db.OAuthAudit.Where(row => row.UserId == userId).ExecuteDeleteAsync(ct);
        await db.McpIdempotency.Where(row => row.UserId == userId).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
