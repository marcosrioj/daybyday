using Npgsql;
using System.Security.Cryptography;
namespace DayByDay.Security;

public record Grant(string Hash, DateTimeOffset ExpiresUtc);
public sealed class Access(NpgsqlDataSource db, Machine machine, Vault vault, TimeProvider clock)
{
    private readonly SemaphoreSlim gate = new(1);
    private DateTimeOffset next;
    private int errors;
    public async Task<byte[]?> ReadOwner(CancellationToken ct)
    {
        await using var q = db.CreateCommand("select envelope from security.owner");
        return (byte[]?)await q.ExecuteScalarAsync(ct);
    }
    public async Task Audit(string scope, string outcome, Guid correlation, CancellationToken ct)
    {
        await using var q = db.CreateCommand("insert into security.audit(scope,outcome,correlation) values($1,$2,$3)");
        q.Parameters.AddWithValue(scope);
        q.Parameters.AddWithValue(outcome);
        q.Parameters.AddWithValue(correlation);
        await q.ExecuteNonQueryAsync(ct);
    }
    public async Task<T> Attempt<T>(string scope, Func<Task<T>> action, CancellationToken ct)
    {
        if (!await gate.WaitAsync(0, ct))
            throw new ApiErrorException("rate_limit", 429);
        var id = Guid.NewGuid();
        try
        {
            if (clock.GetUtcNow() < next)
                throw new ApiErrorException("rate_limit", 429);
            await Audit(scope, "started", id, ct);
            T result;
            try
            {
                result = await action();
            }
            catch
            {
                next = clock.GetUtcNow().AddSeconds(Math.Min(60, Math.Pow(2, Math.Min(6, errors++))));
                await Audit(scope, "failed", id, ct);
                throw;
            }
            errors = 0;
            await Audit(scope, "ok", id, ct);
            return result;
        }
        finally { gate.Release(); }
    }
    public async Task<string> Setup(string bootstrap, string phrase, string recoveryKey, CancellationToken ct)
    {
        if (!Crypto.Equal(Crypto.Digest(bootstrap), machine.Read("bootstrap.sha256")) || await ReadOwner(ct) != null)
            throw ApiErrorException.Denied;
        var kit = new byte[32];
        var dek = RandomNumberGenerator.GetBytes(32);
        try
        {
            if (!Convert.TryFromBase64String(recoveryKey, kit, out var size) || size != 32 ||
              !Crypto.Equal(Convert.ToHexStringLower(SHA256.HashData(kit)), machine.Read("recovery.sha256")))
                throw ApiErrorException.Denied;
            var initial = new Envelope(0, 5, [], [], Crypto.Seal(kit, "kit", dek), Crypto.Seal(dek, "sentinel", "DayByDay"u8));
            var owner = await initial.Wrap(phrase, 5, dek);
            var proof = owner.Recover(kit);
            try
            {
                if (!CryptographicOperations.FixedTimeEquals(proof, dek))
                    throw ApiErrorException.Denied;
            }
            finally { CryptographicOperations.ZeroMemory(proof); }
            await using var q = db.CreateCommand("insert into security.owner(envelope) values ($1) on conflict do nothing");
            q.Parameters.AddWithValue(machine.SignOwner(owner));
            if (await q.ExecuteNonQueryAsync(ct) != 1)
                throw ApiErrorException.Denied;
            return vault.Start(dek, 5);
        }
        finally { CryptographicOperations.ZeroMemory(kit); CryptographicOperations.ZeroMemory(dek); }
    }
    public async Task<string> Unlock(string phrase, CancellationToken ct, Func<byte[], Task<byte[]>> verifyFactor)
    {
        var raw = await ReadOwner(ct) ?? throw ApiErrorException.Denied;
        var owner = machine.Owner(raw);
        var dek = await owner.Unlock(phrase);
        try
        {
            if (owner.Factor is { } factor)
            {
                var verified = await verifyFactor(factor);
                if (verified is not { Length: > 0 })
                    throw ApiErrorException.Denied;
                await using var q = db.CreateCommand("update security.owner set envelope=$1 where envelope=$2");
                q.Parameters.AddWithValue(machine.SignOwner(owner with
                {
                    Factor = verified
                }));
                q.Parameters.AddWithValue(raw);
                if (await q.ExecuteNonQueryAsync(ct) != 1)
                    throw ApiErrorException.Denied;
            }
            return vault.Start(dek, owner.Idle);
        }
        finally { CryptographicOperations.ZeroMemory(dek); }
    }
    public async Task Reauthenticate(string phrase, CancellationToken ct, string? change = null, int idle = 5)
    {
        var raw = await ReadOwner(ct) ?? throw ApiErrorException.Denied;
        var owner = machine.Owner(raw);
        var dek = await owner.Unlock(phrase);
        try
        {
            if (!vault.Matches(dek))
                throw ApiErrorException.Denied;
            if (change == null)
                return;
            var updated = await owner.Wrap(change, idle, dek);
            await using var q = db.CreateCommand("update security.owner set envelope=$1 where envelope=$2");
            q.Parameters.AddWithValue(machine.SignOwner(updated));
            q.Parameters.AddWithValue(raw);
            if (await q.ExecuteNonQueryAsync(ct) != 1)
                throw ApiErrorException.Conflict;
            vault.Lock();
        }
        finally { CryptographicOperations.ZeroMemory(dek); }
    }
    public async Task<string> Rotate(bool enabled, CancellationToken ct)
    {
        var token = enabled ? Crypto.Token() : "";
        var grant = new Grant(Crypto.Digest(token), clock.GetUtcNow().AddDays(enabled ? 1 : 0));
        await using var q = db.CreateCommand("insert into security.muse(grant_data) values($1) on conflict(singleton) do update set grant_data=excluded.grant_data");
        q.Parameters.AddWithValue(machine.Protect("muse/today.read/v1", grant));
        await q.ExecuteNonQueryAsync(ct);
        return token;
    }
    public async Task<Grant?> Current(CancellationToken ct)
    {
        await using var q = db.CreateCommand("select grant_data from security.muse");
        if (await q.ExecuteScalarAsync(ct) is not byte[] data)
            return null;
        var grant = machine.Verify<Grant>("muse/today.read/v1", data);
        return grant.ExpiresUtc > clock.GetUtcNow() ? grant : null;
    }
    public async Task CheckBearer(string header, CancellationToken ct)
    {
        if (!vault.Active || !header.StartsWith("Bearer ", StringComparison.Ordinal) || header.Length != 71 ||
            await Current(ct) is not { } grant || !Crypto.Equal(grant.Hash, Crypto.Digest(header[7..])))
            throw ApiErrorException.Denied;
    }
}
