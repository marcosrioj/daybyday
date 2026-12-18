using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Security.Common.Domain;

public record Envelope(
    int Revision,
    int Idle,
    byte[] Salt,
    byte[] Wrapped,
    byte[] Recovery,
    byte[] Proof,
    byte[]? Factor = null
)
{
    public static Envelope ReadOffline(byte[] value) =>
        JsonSerializer.Deserialize<Envelope>(value.AsSpan(32))!;

    public static void Validate(string phrase, int idle)
    {
        if (
            phrase.Trim().Length < 16
            || phrase.Length > 256
            || phrase.Any(char.IsControl)
            || phrase.Distinct().Count() < 6
            || idle is < 1 or > 60
        )
        {
            throw new ApiErrorException("weak_settings");
        }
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
                Wrapped = Crypto.Seal(kek, $"owner/argon-v1/{Revision + 1}/{idle}", dataKey),
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
        }
    }

    public async Task<byte[]> Unlock(string phrase)
    {
        if (phrase.Length is < 16 or > 256)
        {
            throw ApiErrorException.Denied;
        }

        var kek = await Crypto.Derive(phrase, Salt);
        try
        {
            return Crypto.Open(kek, $"owner/argon-v1/{Revision}/{Idle}", Wrapped);
        }
        catch (CryptographicException)
        {
            throw ApiErrorException.Denied;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
        }
    }

    public byte[] Recover(byte[] recovery)
    {
        var dataKey = Crypto.Open(recovery, "kit", Recovery);
        if (!Crypto.Open(dataKey, "sentinel", Proof).AsSpan().SequenceEqual("DayByDay"u8))
        {
            throw new CryptographicException();
        }

        return dataKey;
    }
}
