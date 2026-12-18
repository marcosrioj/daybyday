using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace DayByDay.Security.Common.Domain;

public static class Crypto
{
    public static string Token() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    public static string Digest(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public static bool Equal(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));

    public static async Task<byte[]> Derive(string phrase, byte[] salt)
    {
        var bytes = Encoding.UTF8.GetBytes(phrase);
        try
        {
            using var argon = new Argon2id(bytes)
            {
                Salt = salt,
                MemorySize = 65536,
                Iterations = 3,
                DegreeOfParallelism = 2,
            };
            return await argon.GetBytesAsync(32);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    public static byte[] Seal(ReadOnlySpan<byte> key, string context, ReadOnlySpan<byte> value)
    {
        var data = new byte[29 + value.Length];
        data[0] = 1;
        RandomNumberGenerator.Fill(data.AsSpan(1, 12));
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(
            data.AsSpan(1, 12),
            value,
            data.AsSpan(29),
            data.AsSpan(13, 16),
            Encoding.UTF8.GetBytes("day/v1/" + context)
        );
        return data;
    }

    public static byte[] Open(ReadOnlySpan<byte> key, string context, byte[] data)
    {
        if (data.Length < 29 || data[0] != 1)
        {
            throw new CryptographicException();
        }

        var plain = new byte[data.Length - 29];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(
            data.AsSpan(1, 12),
            data.AsSpan(29),
            data.AsSpan(13, 16),
            plain,
            Encoding.UTF8.GetBytes("day/v1/" + context)
        );
        return plain;
    }
}
