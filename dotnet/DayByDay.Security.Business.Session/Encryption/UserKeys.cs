using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Encryption;

// The keys of the users in security.users. Each one is sealed with ENV_VAULT_KEY for its own user, so the database holds
// no key that opens anything and a key copied to another user does not work there.
internal sealed class UserKeys(IDbContextFactory<SecurityDbContext> factory, GrantCipher cipher) : IUserKeys
{
    public async Task<UserKey?> Get(Guid userId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var stored = await db
            .Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => user.EncryptionKey)
            .SingleOrDefaultAsync(ct);
        return Open(userId, stored);
    }

    // A new random key, and how it is stored. An installation that has another installation key than the one its users'
    // keys were sealed with, such as after a restore without it, is refused. A key that is sealed now would be lost when the
    // right one is put back.
    public async Task<(UserKey Key, byte[] Stored)> Create(
        SecurityDbContext db,
        Guid userId,
        CancellationToken ct
    )
    {
        var any = await db
            .Users.AsNoTracking()
            .Where(user => user.EncryptionKey != null)
            .OrderBy(user => user.Id)
            .Select(user => new { user.Id, user.EncryptionKey })
            .FirstOrDefaultAsync(ct);
        if (any != null)
        {
            Open(any.Id, any.EncryptionKey);
        }
        var secret = RandomNumberGenerator.GetBytes(UserKey.Size);
        try
        {
            return (new UserKey(userId, secret), cipher.Seal(secret, Place(userId)));
        }
        catch (GrantKeyException)
        {
            throw UserKey.Unavailable;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    public UserKey? Open(Guid userId, byte[]? stored)
    {
        if (stored == null)
        {
            return null;
        }
        byte[] secret;
        try
        {
            secret = cipher.Open(stored, Place(userId));
        }
        catch (Exception error) when (error is GrantKeyException or CryptographicException)
        {
            // The installation key is missing or is another one. Nothing is lost while the right one can be put back.
            throw UserKey.Unavailable;
        }
        try
        {
            return new UserKey(userId, secret);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    // Whether this installation has the installation key that the user's key was sealed with.
    public bool Opens(Guid userId, byte[] stored)
    {
        try
        {
            return Open(userId, stored) != null;
        }
        catch (ApiErrorException)
        {
            return false;
        }
    }

    private static byte[] Place(Guid userId) => [.. userId.ToByteArray(), .. "user key"u8];
}
