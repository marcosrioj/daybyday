using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Abstractions;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DayByDay.Security.Common.Persistence.Stores;

internal sealed class McpGrantStore(SecurityDbContext db, Machine machine, Vault vault, TimeProvider clock)
    : IMcpGrantStore
{
    private const string Purpose = "mcp/access/v1";

    public async Task<(byte[]? Original, Grant? Grant)> Read(CancellationToken ct)
    {
        // Recheck the database on every call so revocation applies even within a single request.
        var data = await db
            .McpGrants.AsNoTracking()
            .Where(grant => grant.Singleton)
            .Select(grant => grant.GrantData)
            .FirstOrDefaultAsync(ct);
        if (data == null)
        {
            return (null, null);
        }

        try
        {
            var grant = machine.Verify<Grant?>(Purpose, data);
            if (grant != null)
            {
                Validate(grant);
            }

            return (data, grant);
        }
        catch (Exception error) when (error is CryptographicException or JsonException)
        {
            throw ApiErrorException.Denied;
        }
    }

    internal static byte[] Protect(Machine machine, Grant? grant)
    {
        if (grant != null)
        {
            Validate(grant);
        }
        // A protected null removes the previous credential without granting DELETE to the host.
        return machine.Protect(Purpose, grant);
    }

    public async Task Save(byte[]? original, Grant? grant, CancellationToken ct)
    {
        var data = Protect(machine, grant);
        if (original != null)
        {
            var changed = await db
                .McpGrants.Where(row => row.Singleton && row.GrantData == original)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.GrantData, data), ct);
            if (changed != 1)
            {
                throw ApiErrorException.Conflict;
            }

            return;
        }

        var entry = db.McpGrants.Add(new McpGrant { GrantData = data });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException error) when (IsGrantConflict(error))
        {
            // The competing first key must survive this stale request.
            throw ApiErrorException.Conflict;
        }
        finally
        {
            entry.State = EntityState.Detached;
        }
    }

    private static bool IsGrantConflict(DbUpdateException error) =>
        error.InnerException is PostgresException postgres
        && postgres.SqlState == PostgresErrorCodes.UniqueViolation
        && postgres.ConstraintName == "mcp_grants_pkey";

    private static void Validate(Grant grant)
    {
        if (
            grant.KeyId == Guid.Empty
            || !IsHexSecret(grant.Hash)
            || !McpScopes.IsValid(grant.Scopes)
            || grant.CreatedUtc == default
            || grant.CreatedUtc.Offset != TimeSpan.Zero
            || grant.ExpiresUtc is { } expiry
                && (expiry.Offset != TimeSpan.Zero || expiry <= grant.CreatedUtc)
        )
        {
            throw ApiErrorException.Denied;
        }
    }

    private static bool IsHexSecret(string? text) =>
        text is { Length: 64 } && text.All(char.IsAsciiHexDigitLower);

    public async Task<Grant> CheckBearer(string header, CancellationToken ct)
    {
        if (
            !vault.Active
            || header is not { Length: 71 }
            || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
        )
        {
            throw ApiErrorException.Denied;
        }

        var token = header[7..];
        if (!IsHexSecret(token))
        {
            throw ApiErrorException.Denied;
        }

        var (_, grant) = await Read(ct);
        if (
            grant == null
            || !grant.IsActive(clock.GetUtcNow())
            || !vault.Active
            || !Crypto.Equal(grant.Hash, Crypto.Digest(token))
        )
        {
            throw ApiErrorException.Denied;
        }

        return grant;
    }
}
