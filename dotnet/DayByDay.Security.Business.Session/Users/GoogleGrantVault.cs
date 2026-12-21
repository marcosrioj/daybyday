using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users;

// AES-256-GCM, with the user ID as associated data so a payload cannot be moved to another user. The key is a
// private file next to the other Google files. It is created on first use, never logged and never archived.
public sealed class GoogleGrantVault(
    Lazy<IDbContextFactory<SecurityDbContext>> database,
    TimeProvider clock,
    string? directory = null
) : IGoogleGrantVault
{
    // The database is resolved on first use, so a host without one still serves the owner.
    private IDbContextFactory<SecurityDbContext> factory => database.Value;

    private const string KeyFile = "user-grants.key";
    private const int Nonce = 12;
    private const int Tag = 16;
    private readonly string? folder = directory ?? Environment.GetEnvironmentVariable("DAY_GOOGLE_DIR");
    private readonly object gate = new();
    private byte[]? key;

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
            var span = payload.AsSpan();
            if (span.Length <= Nonce + Tag)
            {
                throw new CryptographicException();
            }
            var plain = new byte[span.Length - Nonce - Tag];
            using var aes = new AesGcm(Key(), Tag);
            aes.Decrypt(
                span[..Nonce],
                span[(Nonce + Tag)..],
                span.Slice(Nonce, Tag),
                plain,
                userId.ToByteArray()
            );
            return JsonSerializer.Deserialize<GoogleCalendarGrant>(plain);
        }
        catch (Exception error) when (error is CryptographicException or JsonException)
        {
            // A lost or changed key makes every stored grant unreadable. The member connects Google again.
            throw new ApiErrorException("google_reconnect", 503);
        }
    }

    public async Task Save(Guid userId, GoogleCalendarGrant grant, CancellationToken ct)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(grant);
        var payload = new byte[Nonce + Tag + plain.Length];
        RandomNumberGenerator.Fill(payload.AsSpan(0, Nonce));
        using (var aes = new AesGcm(Key(), Tag))
        {
            aes.Encrypt(
                payload.AsSpan(0, Nonce),
                plain,
                payload.AsSpan(Nonce + Tag),
                payload.AsSpan(Nonce, Tag),
                userId.ToByteArray()
            );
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

    private byte[] Key()
    {
        lock (gate)
        {
            if (key != null)
            {
                return key;
            }
            if (OperatingSystem.IsWindows() || string.IsNullOrEmpty(folder))
            {
                throw new ApiErrorException("google_unavailable", 503);
            }
            var path = Path.Combine(folder, KeyFile);
            try
            {
                Directory.CreateDirectory(folder);
                if (!File.Exists(path))
                {
                    var created = RandomNumberGenerator.GetBytes(32);
                    using var stream = new FileStream(
                        path,
                        new FileStreamOptions
                        {
                            Mode = FileMode.CreateNew,
                            Access = FileAccess.Write,
                            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                        }
                    );
                    stream.Write(created);
                }
                var bytes = File.ReadAllBytes(path);
                if (
                    bytes.Length != 32
                    || File.GetUnixFileMode(path) != (UnixFileMode.UserRead | UnixFileMode.UserWrite)
                )
                {
                    throw new ApiErrorException("google_reconnect", 503);
                }
                return key = bytes;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new ApiErrorException("google_unavailable", 503);
            }
        }
    }
}
