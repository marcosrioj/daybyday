using DayByDay.Security.Common.Persistence.Abstractions;
using Npgsql;

namespace DayByDay.Security.Common.Persistence.Stores;

internal sealed class SecurityAuditStore(NpgsqlDataSource db) : ISecurityAuditStore
{
    public async Task Audit(string scope, string outcome, Guid correlation, CancellationToken ct)
    {
        await using var query = db.CreateCommand("insert into security.audit(scope,outcome,correlation) values($1,$2,$3)");
        query.Parameters.AddWithValue(scope);
        query.Parameters.AddWithValue(outcome);
        query.Parameters.AddWithValue(correlation);
        await query.ExecuteNonQueryAsync(ct);
    }
}
