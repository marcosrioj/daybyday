using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Admin;

// The few totals the overview shows. Each is one count, so the overview never reads a row of a member's data.
internal sealed class AdminCounts(IDbContextFactory<SecurityDbContext> factory)
{
    public async Task<Totals> Read(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return new Totals(
            await db.Users.CountAsync(row => row.Role == UserRoles.Member, ct),
            await db.Users.CountAsync(row => row.Role == UserRoles.Member && row.DisabledUtc != null, ct),
            await db.OAuthGrants.CountAsync(row => row.RevokedUtc == null, ct),
            await db.Variables.CountAsync(ct)
        );
    }

    internal sealed record Totals(
        int Members,
        int DisabledMembers,
        int AssistantConnections,
        int SavedVariables
    );
}
