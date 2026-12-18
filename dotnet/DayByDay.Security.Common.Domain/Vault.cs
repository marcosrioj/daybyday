using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Security.Common.Domain;

// Exactly one active unlock generation per installation. No caller receives the data key.
public sealed class Vault(TimeProvider clock) : IDisposable
{
    private readonly Lock gate = new();
    private byte[]? key;
    private string? session;
    private CancellationTokenSource? lifetime;
    private DateTimeOffset idleUntil,
        deadline;
    public int Idle { get; private set; } = 5;

    public string Start(byte[] secret, int idle)
    {
        lock (gate)
        {
            Lock();
            key = secret.ToArray();
            Idle = idle;
            idleUntil = clock.GetUtcNow().AddMinutes(idle);
            deadline = clock.GetUtcNow().AddHours(8);
            lifetime = new();
            return session = Crypto.Token();
        }
    }

    public void Lock()
    {
        lock (gate)
        {
            if (key == null)
            {
                return;
            }

            CryptographicOperations.ZeroMemory(key);
            key = null;
            session = null;
            var old = lifetime;
            lifetime = null;
            _ = old!.CancelAsync();
        }
    }

    public bool Active
    {
        get
        {
            lock (gate)
            {
                var now = clock.GetUtcNow();
                if (now >= idleUntil || now >= deadline)
                {
                    Lock();
                }

                return key != null;
            }
        }
    }

    public CancellationToken Authorize(string? cookie, bool delegated = false, bool activity = false)
    {
        lock (gate)
        {
            if (!Active || (!delegated && (cookie == null || !Crypto.Equal(session!, cookie))))
            {
                throw ApiErrorException.Denied;
            }

            if (activity && !delegated)
            {
                idleUntil = clock.GetUtcNow().AddMinutes(Idle);
            }

            return lifetime!.Token;
        }
    }

    public bool Matches(byte[] secret)
    {
        lock (gate)
        {
            return Active && CryptographicOperations.FixedTimeEquals(secret, key);
        }
    }

    public byte[] Encrypt<T>(string purpose, T value)
    {
        lock (gate)
        {
            if (!Active)
            {
                throw ApiErrorException.Denied;
            }

            var plain = JsonSerializer.SerializeToUtf8Bytes(value);
            try
            {
                return Crypto.Seal(key!, purpose, plain);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plain);
            }
        }
    }

    public T Decrypt<T>(string purpose, byte[] value)
    {
        lock (gate)
        {
            if (!Active)
            {
                throw ApiErrorException.Denied;
            }

            var plain = Crypto.Open(key!, purpose, value);
            try
            {
                return JsonSerializer.Deserialize<T>(plain)!;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plain);
            }
        }
    }

    public void Dispose() => Lock();
}
