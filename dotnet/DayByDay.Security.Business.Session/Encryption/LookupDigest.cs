using System.Security.Cryptography;
using System.Text;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.Encryption;

// HMAC-SHA256 with a key derived from ENV_VAULT_KEY for each purpose.
internal sealed class LookupDigest(GrantCipher cipher) : ILookupDigest
{
    public string Of(string value, string purpose)
    {
        byte[] key;
        try
        {
            key = cipher.Derive(Encoding.UTF8.GetBytes($"daybyday lookup {purpose}"));
        }
        catch (GrantKeyException)
        {
            throw UserKey.Unavailable;
        }
        try
        {
            return Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(value)));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
