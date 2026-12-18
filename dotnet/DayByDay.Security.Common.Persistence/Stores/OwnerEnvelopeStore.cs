using DayByDay.Security.Common.Domain;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.Abstractions;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DayByDay.Security.Common.Persistence.Stores;

internal sealed class OwnerEnvelopeStore(SecurityDbContext db, Machine machine) : IOwnerEnvelopeStore
{
    public Task<bool> Exists(CancellationToken ct) => db.Owners.AsNoTracking().AnyAsync(ct);

    public async Task<(byte[] Original, Envelope Owner)> Read(CancellationToken ct)
    {
        var original = await db.Owners.AsNoTracking()
            .Where(owner => owner.Singleton)
            .Select(owner => owner.Envelope)
            .FirstOrDefaultAsync(ct) ?? throw ApiErrorException.Denied;
        return (original, machine.Owner(original));
    }

    public async Task<bool> TryInsert(Envelope owner, Grant initialGrant, CancellationToken ct)
    {
        // Commit both singleton rows in one EF transaction. Unlock and recovery never issue a key.
        var grant = db.McpGrants.Add(new McpGrant { GrantData = McpGrantStore.Protect(machine, initialGrant) });
        var entry = db.Owners.Add(new Owner { Envelope = machine.SignOwner(owner) });
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "owner_pkey" or "mcp_grants_pkey" })
        {
            return false;
        }
        finally
        {
            entry.State = EntityState.Detached;
            grant.State = EntityState.Detached;
        }
    }

    public async Task<bool> TryReplace(byte[] original, Envelope updated, CancellationToken ct)
    {
        // Match the exact signed bytes read before passphrase or authenticator verification.
        var signed = machine.SignOwner(updated);
        return await db.Owners
            .Where(owner => owner.Singleton && owner.Envelope == original)
            .ExecuteUpdateAsync(setters => setters.SetProperty(owner => owner.Envelope, signed), ct) == 1;
    }
}
