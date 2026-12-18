using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Security.Common.Domain;

public sealed class Machine(string path)
{
    public string Read(string name) => File.ReadAllText(Path.Combine(path, name)).Trim();

    private readonly Lazy<byte[]> key = new(() =>
        Convert.FromBase64String(File.ReadAllText(Path.Combine(path, "machine")))
    );

    public byte[] Protect<T>(string purpose, T value) =>
        Crypto.Seal(key.Value, purpose, JsonSerializer.SerializeToUtf8Bytes(value));

    public T Verify<T>(string purpose, byte[] data) =>
        JsonSerializer.Deserialize<T>(Crypto.Open(key.Value, purpose, data))!;

    public byte[] SignOwner(Envelope owner)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(owner);
        return [.. HMACSHA256.HashData(key.Value, bytes), .. bytes];
    }

    public Envelope Owner(byte[] bytes)
    {
        if (
            !CryptographicOperations.FixedTimeEquals(
                bytes.AsSpan(0, 32),
                HMACSHA256.HashData(key.Value, bytes.AsSpan(32))
            )
        )
        {
            throw ApiErrorException.Denied;
        }

        return Envelope.ReadOffline(bytes);
    }
}
