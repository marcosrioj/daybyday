using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.Abstractions;
using DayByDay.Security.Common.Persistence.Models;
using Npgsql;

namespace DayByDay.Security.Common.Persistence.Stores;

internal sealed class MuseGrantStore(NpgsqlDataSource db, Machine machine, Vault vault, TimeProvider clock)
    : IMuseGrantStore
{
    private const string Purpose = "muse/today.read/v1";

    public async Task<Grant?> Current(CancellationToken ct)
    {
        await using var query = db.CreateCommand("select grant_data from security.muse");
        if (await query.ExecuteScalarAsync(ct) is not byte[] data)
            return null;
        var grant = machine.Verify<Grant>(Purpose, data);
        return grant.ExpiresUtc > clock.GetUtcNow() ? grant : null;
    }

    public async Task Save(Grant grant, CancellationToken ct)
    {
        await using var query = db.CreateCommand("""
            insert into security.muse(grant_data) values($1)
            on conflict(singleton) do update set grant_data=excluded.grant_data
            """);
        query.Parameters.AddWithValue(machine.Protect(Purpose, grant));
        await query.ExecuteNonQueryAsync(ct);
    }

    public async Task CheckBearer(string header, CancellationToken ct)
    {
        if (!vault.Active || !header.StartsWith("Bearer ", StringComparison.Ordinal) || header.Length != 71 ||
            await Current(ct) is not { } grant || !Crypto.Equal(grant.Hash, Crypto.Digest(header[7..])))
            throw ApiErrorException.Denied;
    }
}
