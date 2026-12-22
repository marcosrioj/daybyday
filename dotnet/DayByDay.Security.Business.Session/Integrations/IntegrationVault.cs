using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Integrations;

// The connected accounts in security.integrations. Each payload is sealed with the host's ENV_VAULT_KEY for its own user
// and provider, so a row copied to another user cannot be opened.
internal sealed class IntegrationVault(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock,
    GrantCipher cipher
) : IIntegrationVault
{
    public async Task<IntegrationGrant?> Get(Guid userId, string provider, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return Open(userId, provider, await Payload(db, userId, provider).SingleOrDefaultAsync(ct));
    }

    public IntegrationGrant? Peek(Guid userId, string provider)
    {
        using var db = factory.CreateDbContext();
        return Open(userId, provider, Payload(db, userId, provider).SingleOrDefault());
    }

    public async Task Save(Guid userId, IntegrationGrant grant, CancellationToken ct)
    {
        byte[] payload;
        try
        {
            payload = cipher.Seal(
                JsonSerializer.SerializeToUtf8Bytes(grant),
                Associated(userId, grant.Provider)
            );
        }
        catch (GrantKeyException error)
        {
            throw Unusable(error);
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        // One account belongs to one user. Two users of one account would sync the same records twice.
        if (await Taken(db, userId, grant, ct))
        {
            throw InUse();
        }
        var now = clock.GetUtcNow();
        var row = await db
            .Integrations.Where(item => item.UserId == userId && item.Provider == grant.Provider)
            .SingleOrDefaultAsync(ct);
        if (row == null)
        {
            db.Integrations.Add(
                new IntegrationEntry
                {
                    UserId = userId,
                    Provider = grant.Provider,
                    Subject = grant.Subject,
                    Email = grant.Email,
                    Payload = payload,
                    CreatedUtc = now,
                    UpdatedUtc = now,
                }
            );
        }
        else
        {
            row.Subject = grant.Subject;
            row.Email = grant.Email;
            row.Payload = payload;
            row.UpdatedUtc = now;
        }
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (!ct.IsCancellationRequested)
        {
            // Two users connected the same account at the same time. The unique index lets one through.
            await using var check = await factory.CreateDbContextAsync(ct);
            if (await Taken(check, userId, grant, ct))
            {
                throw InUse();
            }
            throw;
        }
    }

    public async Task<bool> Remove(Guid userId, string provider, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db
                .Integrations.Where(row => row.UserId == userId && row.Provider == provider)
                .ExecuteDeleteAsync(ct) > 0;
    }

    public async Task<ConnectedAccount[]> List(Guid userId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db
            .Integrations.AsNoTracking()
            .Where(row => row.UserId == userId)
            .OrderBy(row => row.Provider)
            .Select(row => new ConnectedAccount(row.Provider, row.Email, row.UpdatedUtc))
            .Take(100)
            .ToArrayAsync(ct);
    }

    public async Task<Guid[]> Users(CancellationToken ct)
    {
        const int page = 1000;
        var users = new List<Guid>();
        await using var db = await factory.CreateDbContextAsync(ct);
        while (true)
        {
            var after = users.Count == 0 ? Guid.Empty : users[^1];
            var next = await db
                .Users.AsNoTracking()
                .Where(user =>
                    user.Id > after
                    && user.DisabledUtc == null
                    && db.Integrations.Any(row => row.UserId == user.Id)
                )
                .OrderBy(user => user.Id)
                .Select(user => user.Id)
                .Take(page)
                .ToArrayAsync(ct);
            users.AddRange(next);
            if (next.Length < page)
            {
                return [.. users];
            }
        }
    }

    public async Task<Guid[]> FindByEmail(string provider, string email, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db
            .Integrations.AsNoTracking()
            .Where(row =>
                row.Provider == provider
                && row.Email == email
                && db.Users.Any(user => user.Id == row.UserId && user.DisabledUtc == null)
            )
            .OrderBy(row => row.UserId)
            .Select(row => row.UserId)
            .Take(10)
            .ToArrayAsync(ct);
    }

    private static IQueryable<byte[]> Payload(SecurityDbContext db, Guid userId, string provider) =>
        db
            .Integrations.AsNoTracking()
            .Where(row => row.UserId == userId && row.Provider == provider)
            .Select(row => row.Payload);

    private static Task<bool> Taken(
        SecurityDbContext db,
        Guid userId,
        IntegrationGrant grant,
        CancellationToken ct
    ) =>
        db.Integrations.AnyAsync(
            row => row.Provider == grant.Provider && row.Subject == grant.Subject && row.UserId != userId,
            ct
        );

    private IntegrationGrant? Open(Guid userId, string provider, byte[]? payload)
    {
        if (payload == null)
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize<IntegrationGrant>(
                cipher.Open(payload, Associated(userId, provider))
            );
        }
        catch (Exception error) when (error is CryptographicException or JsonException)
        {
            // A lost or changed key makes every stored grant unreadable. The user connects the account again.
            throw new ApiErrorException("provider_reconnect", 503);
        }
        catch (GrantKeyException error)
        {
            throw Unusable(error);
        }
    }

    private static byte[] Associated(Guid userId, string provider) =>
        [.. userId.ToByteArray(), .. Encoding.ASCII.GetBytes(provider)];

    private static ApiErrorException InUse() => new("integration_in_use", 409);

    private static ApiErrorException Unusable(GrantKeyException error) =>
        new(error.Unreadable ? "provider_reconnect" : "provider_unavailable", 503);
}
