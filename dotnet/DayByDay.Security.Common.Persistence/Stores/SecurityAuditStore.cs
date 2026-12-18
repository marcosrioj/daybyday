using DayByDay.Security.Common.Persistence.Abstractions;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Common.Persistence.Stores;

internal sealed class SecurityAuditStore(IDbContextFactory<SecurityDbContext> factory, TimeProvider clock)
    : ISecurityAuditStore
{
    public async Task Audit(string scope, string outcome, Guid correlation, CancellationToken ct)
    {
        // Each audit write commits independently of the credential operation it records.
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Audit.Add(
            new AuditEntry
            {
                // Supply both values to avoid requesting generated columns from the insert-only audit table.
                Id = Guid.NewGuid(),
                OccurredUtc = clock.GetUtcNow(),
                Scope = scope,
                Outcome = outcome,
                Correlation = correlation,
            }
        );
        await db.SaveChangesAsync(ct);
    }
}
