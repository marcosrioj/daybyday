using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Konscious.Security.Cryptography;

namespace DayByDay.Security;

public sealed class ApiErrorException(string code, int status = 422) : Exception(code)
{
    public int Status => status;
    public static ApiErrorException Denied => new("access_denied", 401);
    public static ApiErrorException Conflict => new("revision_conflict", 409);
}

public static class Crypto
{
    public static string Token() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    public static string Digest(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    public static bool Equal(string left, string right) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));

    public static async Task<byte[]> Derive(string phrase, byte[] salt)
    {
        var bytes = Encoding.UTF8.GetBytes(phrase);
        try
        {
            using var argon = new Argon2id(bytes) { Salt = salt, MemorySize = 65536, Iterations = 3, DegreeOfParallelism = 2 };
            return await argon.GetBytesAsync(32);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public static byte[] Seal(ReadOnlySpan<byte> key, string context, ReadOnlySpan<byte> value)
    {
        var data = new byte[29 + value.Length];
        data[0] = 1;
        RandomNumberGenerator.Fill(data.AsSpan(1, 12));
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(data.AsSpan(1, 12), value, data.AsSpan(29), data.AsSpan(13, 16), Encoding.UTF8.GetBytes("day/v1/" + context));
        return data;
    }
    public static byte[] Open(ReadOnlySpan<byte> key, string context, byte[] data)
    {
        if (data.Length < 29 || data[0] != 1)
            throw new CryptographicException();
        var plain = new byte[data.Length - 29];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(data.AsSpan(1, 12), data.AsSpan(29), data.AsSpan(13, 16), plain, Encoding.UTF8.GetBytes("day/v1/" + context));
        return plain;
    }
}

public sealed class Machine(string path)
{
    public string Read(string name) => File.ReadAllText(Path.Combine(path, name)).Trim();
    private readonly Lazy<byte[]> key = new(() => Convert.FromBase64String(File.ReadAllText(Path.Combine(path, "machine"))));
    public byte[] Protect<T>(string purpose, T value) => Crypto.Seal(key.Value, purpose, JsonSerializer.SerializeToUtf8Bytes(value));
    public T Verify<T>(string purpose, byte[] data) => JsonSerializer.Deserialize<T>(Crypto.Open(key.Value, purpose, data))!;
    public byte[] SignOwner(Envelope owner)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(owner);
        return [.. HMACSHA256.HashData(key.Value, bytes), .. bytes];
    }
    public Envelope Owner(byte[] bytes)
    {
        if (!CryptographicOperations.FixedTimeEquals(bytes.AsSpan(0, 32), HMACSHA256.HashData(key.Value, bytes.AsSpan(32))))
            throw ApiErrorException.Denied;
        return Envelope.ReadOffline(bytes);
    }
}

public record Envelope(int Revision, int Idle, byte[] Salt, byte[] Wrapped, byte[] Recovery, byte[] Proof, byte[]? Factor = null)
{
    public static Envelope ReadOffline(byte[] value) => JsonSerializer.Deserialize<Envelope>(value.AsSpan(32))!;
    public static void Validate(string phrase, int idle)
    {
        if (phrase.Trim().Length < 16 || phrase.Length > 256 || phrase.Any(char.IsControl) || phrase.Distinct().Count() < 6 || idle is < 1 or > 60)
            throw new ApiErrorException("weak_settings");
    }
    public async Task<Envelope> Wrap(string phrase, int idle, byte[] dataKey)
    {
        Validate(phrase, idle);
        var salt = RandomNumberGenerator.GetBytes(16);
        var kek = await Crypto.Derive(phrase, salt);
        try
        {
            return this with
            {
                Revision = Revision + 1,
                Idle = idle,
                Salt = salt,
                Wrapped = Crypto.Seal(kek, $"owner/argon-v1/{Revision + 1}/{idle}", dataKey)
            };
        }
        finally { CryptographicOperations.ZeroMemory(kek); }
    }
    public async Task<byte[]> Unlock(string phrase)
    {
        if (phrase.Length is < 16 or > 256)
            throw ApiErrorException.Denied;
        var kek = await Crypto.Derive(phrase, Salt);
        try
        {
            return Crypto.Open(kek, $"owner/argon-v1/{Revision}/{Idle}", Wrapped);
        }
        catch (CryptographicException) { throw ApiErrorException.Denied; }
        finally { CryptographicOperations.ZeroMemory(kek); }
    }
    public byte[] Recover(byte[] recovery)
    {
        var dataKey = Crypto.Open(recovery, "kit", Recovery);
        if (!Crypto.Open(dataKey, "sentinel", Proof).AsSpan().SequenceEqual("DayByDay"u8))
            throw new CryptographicException();
        return dataKey;
    }
}
