using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users;

// The member's Google grant, sealed by the shared GrantCipher with the user ID as associated data, so a payload
// cannot be moved to another user. The key is a private file next to the other Google files.
public sealed class GoogleGrantVault(
    Lazy<IDbContextFactory<SecurityDbContext>> database,
    TimeProvider clock,
    string? directory = null
) : IGoogleGrantVault
{
    // The database is resolved on first use, so a host without one still serves the owner.
    private IDbContextFactory<SecurityDbContext> factory => database.Value;

    private readonly GrantCipher cipher = GrantCipher.For(
        directory ?? Environment.GetEnvironmentVariable("DAY_GOOGLE_DIR")
    );

    public async Task<GoogleCalendarGrant?> Get(Guid userId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return Open(
            userId,
            await db
                .GoogleGrants.AsNoTracking()
                .Where(row => row.UserId == userId)
                .Select(row => row.Payload)
                .SingleOrDefaultAsync(ct)
        );
    }

    public GoogleCalendarGrant? Peek(Guid userId)
    {
        using var db = factory.CreateDbContext();
        return Open(
            userId,
            db.GoogleGrants.AsNoTracking()
                .Where(row => row.UserId == userId)
                .Select(row => row.Payload)
                .SingleOrDefault()
        );
    }

    private GoogleCalendarGrant? Open(Guid userId, byte[]? payload)
    {
        if (payload == null)
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize<GoogleCalendarGrant>(
                cipher.Open(payload, userId.ToByteArray())
            );
        }
        catch (Exception error) when (error is CryptographicException or JsonException)
        {
            // A lost or changed key makes every stored grant unreadable. The member connects Google again.
            throw new ApiErrorException("google_reconnect", 503);
        }
        catch (GrantKeyException error)
        {
            throw Unusable(error);
        }
    }

    public async Task Save(Guid userId, GoogleCalendarGrant grant, CancellationToken ct)
    {
        byte[] payload;
        try
        {
            payload = cipher.Seal(JsonSerializer.SerializeToUtf8Bytes(grant), userId.ToByteArray());
        }
        catch (GrantKeyException error)
        {
            throw Unusable(error);
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();
        var row = await db.GoogleGrants.Where(item => item.UserId == userId).SingleOrDefaultAsync(ct);
        if (row == null)
        {
            db.GoogleGrants.Add(
                new GoogleGrantEntry
                {
                    UserId = userId,
                    Payload = payload,
                    CreatedUtc = now,
                    UpdatedUtc = now,
                }
            );
        }
        else
        {
            row.Payload = payload;
            row.UpdatedUtc = now;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> Remove(Guid userId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.GoogleGrants.Where(row => row.UserId == userId).ExecuteDeleteAsync(ct) > 0;
    }

    public async Task<Guid[]> Users(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db
            .GoogleGrants.AsNoTracking()
            .OrderBy(row => row.UserId)
            .Select(row => row.UserId)
            .Take(1000)
            .ToArrayAsync(ct);
    }

    private static ApiErrorException Unusable(GrantKeyException error) =>
        new(error.Unreadable ? "google_reconnect" : "google_unavailable", 503);
}
