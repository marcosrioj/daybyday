using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.Abstractions;
using Npgsql;

namespace DayByDay.Security.Common.Persistence.Stores;

internal sealed class OwnerEnvelopeStore(NpgsqlDataSource db, Machine machine) : IOwnerEnvelopeStore
{
    public async Task<bool> Exists(CancellationToken ct)
    {
        await using var query = db.CreateCommand("select exists(select 1 from security.owner)");
        return await query.ExecuteScalarAsync(ct) is true;
    }

    public async Task<(byte[] Original, Envelope Owner)> Read(CancellationToken ct)
    {
        await using var query = db.CreateCommand("select envelope from security.owner");
        if (await query.ExecuteScalarAsync(ct) is not byte[] original)
            throw ApiErrorException.Denied;
        return (original, machine.Owner(original));
    }

    public async Task<bool> TryInsert(Envelope owner, CancellationToken ct)
    {
        await using var query = db.CreateCommand("insert into security.owner(envelope) values ($1) on conflict do nothing");
        query.Parameters.AddWithValue(machine.SignOwner(owner));
        return await query.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<bool> TryReplace(byte[] original, Envelope updated, CancellationToken ct)
    {
        // Match the exact signed bytes read before passphrase or authenticator verification.
        await using var query = db.CreateCommand("update security.owner set envelope=$1 where envelope=$2");
        query.Parameters.AddWithValue(machine.SignOwner(updated));
        query.Parameters.AddWithValue(original);
        return await query.ExecuteNonQueryAsync(ct) == 1;
    }
}
