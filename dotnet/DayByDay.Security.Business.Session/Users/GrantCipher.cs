using System.Security.Cryptography;

namespace DayByDay.Security.Business.Session.Users;

// AES-256-GCM with a caller-chosen associated value, so a payload cannot be moved to another user or purpose.
// The installation key comes from the host as ENV_VAULT_KEY: 32 random bytes in base64. Nothing is written to disk, the
// key is never logged and it is not in the database, so a copied dump alone cannot open a payload.
internal sealed class GrantCipher
{
    // What a payload adds to its text: the nonce and the tag that come before it.
    public const int Overhead = Nonce + Tag;

    private const int Nonce = 12;
    private const int Tag = 16;
    private readonly Lazy<byte[]> key;

    private GrantCipher(Func<string?> source) => key = new Lazy<byte[]>(() => Decode(source()));

    public static GrantCipher FromEnvironment() =>
        new(() => Environment.GetEnvironmentVariable("ENV_VAULT_KEY"));

    // For a host or a test that holds the key itself.
    public static GrantCipher For(string? base64Key) => new(() => base64Key);

    public byte[] Seal(ReadOnlySpan<byte> plain, ReadOnlySpan<byte> associated)
    {
        var payload = new byte[Overhead + plain.Length];
        Seal(key.Value, plain, associated, payload);
        return payload;
    }

    // A key of its own for another purpose. The installation key itself never leaves this class.
    public byte[] Derive(ReadOnlySpan<byte> purpose) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, key.Value, 32, salt: [], info: purpose.ToArray());

    // Throws CryptographicException when the payload, the key or the associated value is not the one that sealed it.
    public byte[] Open(ReadOnlySpan<byte> payload, ReadOnlySpan<byte> associated) =>
        Open(key.Value, payload, associated);

    // The same with a key that was opened with the installation key, such as the one of a file.
    public static void Seal(
        ReadOnlySpan<byte> key,
        ReadOnlySpan<byte> plain,
        ReadOnlySpan<byte> associated,
        Span<byte> payload
    )
    {
        RandomNumberGenerator.Fill(payload[..Nonce]);
        using var aes = new AesGcm(key, Tag);
        aes.Encrypt(payload[..Nonce], plain, payload[Overhead..], payload.Slice(Nonce, Tag), associated);
    }

    public static byte[] Open(
        ReadOnlySpan<byte> key,
        ReadOnlySpan<byte> payload,
        ReadOnlySpan<byte> associated
    )
    {
        if (payload.Length <= Overhead)
        {
            throw new CryptographicException();
        }
        var plain = new byte[payload.Length - Overhead];
        using var aes = new AesGcm(key, Tag);
        aes.Decrypt(payload[..Nonce], payload[Overhead..], payload.Slice(Nonce, Tag), plain, associated);
        return plain;
    }

    private static byte[] Decode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new GrantKeyException(false);
        }
        try
        {
            var bytes = Convert.FromBase64String(value.Trim());
            return bytes.Length == 32 ? bytes : throw new GrantKeyException(true);
        }
        catch (FormatException)
        {
            throw new GrantKeyException(true);
        }
    }
}

// The key cannot be used. Unreadable means a value is set but is not 32 bytes of base64, so a person must look at it.
// Otherwise the host gave none. Each vault turns this into the error code of its own feature.
internal sealed class GrantKeyException(bool unreadable) : Exception("The vault key cannot be used.")
{
    public bool Unreadable { get; } = unreadable;
}
