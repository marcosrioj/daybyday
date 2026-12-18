using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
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
        var original = await db
            .Owners.AsNoTracking()
            .Where(owner => owner.Singleton)
            .Select(owner => owner.Envelope)
            .FirstOrDefaultAsync(ct)
            ?? throw ApiErrorException.Denied;
        return (original, machine.Owner(original));
    }

    public async Task<bool> TryInsert(Envelope owner, Grant initialGrant, CancellationToken ct)
    {
        // Commit both singleton rows in one EF transaction. Unlock and recovery never issue a key.
        var grant = db.McpGrants.Add(
            new McpGrant { GrantData = McpGrantStore.Protect(machine, initialGrant) }
        );
        var entry = db.Owners.Add(new Owner { Envelope = machine.SignOwner(owner) });
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException error) when (IsRegistrationConflict(error))
        {
            return false;
        }
        finally
        {
            entry.State = EntityState.Detached;
            grant.State = EntityState.Detached;
        }
    }

    private static bool IsRegistrationConflict(DbUpdateException error) =>
        error.InnerException is PostgresException postgres
        && postgres.SqlState == PostgresErrorCodes.UniqueViolation
        && postgres.ConstraintName is "owner_pkey" or "mcp_grants_pkey";

    public async Task<bool> TryReplace(byte[] original, Envelope updated, CancellationToken ct)
    {
        // Match the exact signed bytes read before passphrase or authenticator verification.
        var signed = machine.SignOwner(updated);
        var changed = await db
            .Owners.Where(owner => owner.Singleton && owner.Envelope == original)
            .ExecuteUpdateAsync(setters => setters.SetProperty(owner => owner.Envelope, signed), ct);
        return changed == 1;
    }
}
