using System.Security.Cryptography;
using System.Text;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.Encryption;

// A sealed file is a mark, the random key of the file sealed with ENV_VAULT_KEY, and the content sealed with that key by
// AES-256-GCM. The mark says what the file is to a person who finds it in the store.
internal sealed class FileVault(GrantCipher cipher) : IFileVault
{
    private const int KeySize = 32;

    private static ReadOnlySpan<byte> Mark => "daybyday sealed file 1\n"u8;

    public bool IsSealed(ReadOnlySpan<byte> file) => file.StartsWith(Mark);

    public byte[] Seal(ReadOnlySpan<byte> content, string name)
    {
        var secret = RandomNumberGenerator.GetBytes(KeySize);
        try
        {
            var place = Encoding.UTF8.GetBytes(name);
            var key = cipher.Seal(secret, [.. "file key "u8, .. place]);
            var file = new byte[Mark.Length + key.Length + GrantCipher.Overhead + content.Length];
            Mark.CopyTo(file);
            key.CopyTo(file, Mark.Length);
            GrantCipher.Seal(secret, content, place, file.AsSpan(Mark.Length + key.Length));
            return file;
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

    public byte[] Open(ReadOnlySpan<byte> file, string name)
    {
        const int sealedKey = GrantCipher.Overhead + KeySize;
        if (!IsSealed(file) || file.Length < Mark.Length + sealedKey + GrantCipher.Overhead)
        {
            throw UserKey.Unavailable;
        }
        try
        {
            var place = Encoding.UTF8.GetBytes(name);
            var secret = cipher.Open(file.Slice(Mark.Length, sealedKey), [.. "file key "u8, .. place]);
            try
            {
                return GrantCipher.Open(secret, file[(Mark.Length + sealedKey)..], place);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(secret);
            }
        }
        catch (Exception error) when (error is GrantKeyException or CryptographicException)
        {
            throw UserKey.Unavailable;
        }
    }
}
