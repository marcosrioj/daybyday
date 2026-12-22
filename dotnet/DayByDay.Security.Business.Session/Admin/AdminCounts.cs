using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Admin;

// The few totals the overview shows. Each is one count, so the overview never reads a row of a user's data.
internal sealed class AdminCounts(IDbContextFactory<SecurityDbContext> factory)
{
    public async Task<Totals> Read(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return new Totals(
            await db.Users.CountAsync(ct),
            await db.Users.CountAsync(row => row.DisabledUtc != null, ct),
            await db.OAuthGrants.CountAsync(row => row.RevokedUtc == null, ct),
            await db.Variables.CountAsync(ct)
        );
    }

    internal sealed record Totals(int Users, int DisabledUsers, int AssistantConnections, int SavedVariables);
}
