using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Security.Common.Domain;

// The key that encrypts what one user keeps in questions, answers and activity. It comes from 32 random bytes that
// belong to that user alone. One key derived from them encrypts text with AES-256-GCM and another makes digests.
// A sealed text is bound to its user, its row and its field, so a value that is moved to another place in the database
// does not open there.
public sealed class UserKey
{
    public const int Size = 32;

    // The first byte of a sealed text, so another way to encrypt can be told apart one day.
    private const byte Version = 1;
    private const int Nonce = 12;
    private const int Tag = 16;
    private const int Header = 1 + Nonce + Tag;

    // A text that is not valid Unicode is refused instead of being changed in silence.
    private static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

    private readonly byte[] user;
    private readonly byte[] text = new byte[Size];
    private readonly byte[] digest = new byte[Size];

    public UserKey(Guid userId, ReadOnlySpan<byte> secret)
    {
        if (secret.Length != Size)
        {
            throw new ArgumentException($"A user key has {Size} bytes.", nameof(secret));
        }
        user = userId.ToByteArray();
        HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, text, salt: [], "daybyday user text"u8);
        HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, digest, salt: [], "daybyday user digest"u8);
    }

    // What a caller is told when a text cannot be opened: the installation key is missing or is another one, or the row
    // was changed outside DayByDay. The reason never says more.
    public static ApiErrorException Unavailable => new("encryption_unavailable", 503);

    // The text as it is stored, in base64. An empty text has nothing to hide and stays empty.
    [return: NotNullIfNotNull(nameof(value))]
    public string? Seal(string? value, Guid row, string field)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }
        var plain = Utf8.GetBytes(value);
        var payload = new byte[Header + plain.Length];
        payload[0] = Version;
        var nonce = payload.AsSpan(1, Nonce);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(text, Tag);
        aes.Encrypt(nonce, plain, payload.AsSpan(Header), payload.AsSpan(1 + Nonce, Tag), Place(row, field));
        return Convert.ToBase64String(payload);
    }

    // Throws encryption_unavailable when the text was not sealed with this key for this row and field. A plain text is
    // refused too, so nobody can put one in the place of a sealed one.
    [return: NotNullIfNotNull(nameof(value))]
    public string? Open(string? value, Guid row, string field)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }
        try
        {
            var payload = Convert.FromBase64String(value);
            if (payload.Length <= Header || payload[0] != Version)
            {
                throw Unavailable;
            }
            var plain = new byte[payload.Length - Header];
            using var aes = new AesGcm(text, Tag);
            aes.Decrypt(
                payload.AsSpan(1, Nonce),
                payload.AsSpan(Header),
                payload.AsSpan(1 + Nonce, Tag),
                plain,
                Place(row, field)
            );
            return Utf8.GetString(plain);
        }
        catch (Exception error) when (error is FormatException or CryptographicException)
        {
            throw Unavailable;
        }
    }

    // A digest that only the holder of the key can make, so a copy of it confirms no guess about what was digested. The same
    // text has another digest in another field.
    public string Digest(string value, string field) =>
        Convert.ToHexString(HMACSHA256.HashData(digest, Utf8.GetBytes($"{field}\n{value}")));

    private byte[] Place(Guid row, string field) =>
        [.. user, .. row.ToByteArray(), .. Encoding.ASCII.GetBytes(field)];
}
