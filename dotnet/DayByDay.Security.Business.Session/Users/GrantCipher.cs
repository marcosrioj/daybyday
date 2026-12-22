using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace DayByDay.Security.Business.Session.Users;

// AES-256-GCM with a caller-chosen associated value, so a payload cannot be moved to another user or purpose.
// The key is one private file in the Google folder. It is created on first use, never logged and never archived.
// Every vault that opens the same folder shares one instance, so two of them never race to create the file.
internal sealed class GrantCipher
{
    internal const string KeyFile = "user-grants.key";
    private const int Nonce = 12;
    private const int Tag = 16;
    private static readonly ConcurrentDictionary<string, GrantCipher> Known = new();
    private readonly string? folder;
    private readonly object gate = new();
    private byte[]? key;

    private GrantCipher(string? directory) => folder = directory;

    public static GrantCipher For(string? directory) =>
        string.IsNullOrEmpty(directory) ? new GrantCipher(null) : Known.GetOrAdd(directory, d => new(d));

    public byte[] Seal(ReadOnlySpan<byte> plain, ReadOnlySpan<byte> associated)
    {
        var payload = new byte[Nonce + Tag + plain.Length];
        RandomNumberGenerator.Fill(payload.AsSpan(0, Nonce));
        using var aes = new AesGcm(Key(), Tag);
        aes.Encrypt(
            payload.AsSpan(0, Nonce),
            plain,
            payload.AsSpan(Nonce + Tag),
            payload.AsSpan(Nonce, Tag),
            associated
        );
        return payload;
    }

    // Throws CryptographicException when the payload, the key or the associated value is not the one that sealed it.
    public byte[] Open(ReadOnlySpan<byte> payload, ReadOnlySpan<byte> associated)
    {
        if (payload.Length <= Nonce + Tag)
        {
            throw new CryptographicException();
        }
        var plain = new byte[payload.Length - Nonce - Tag];
        using var aes = new AesGcm(Key(), Tag);
        aes.Decrypt(payload[..Nonce], payload[(Nonce + Tag)..], payload.Slice(Nonce, Tag), plain, associated);
        return plain;
    }

    private byte[] Key()
    {
        lock (gate)
        {
            if (key != null)
            {
                return key;
            }
            if (OperatingSystem.IsWindows() || string.IsNullOrEmpty(folder))
            {
                throw new GrantKeyException(false);
            }
            var path = Path.Combine(folder, KeyFile);
            try
            {
                Directory.CreateDirectory(folder);
                if (!File.Exists(path))
                {
                    var created = RandomNumberGenerator.GetBytes(32);
                    using var stream = new FileStream(
                        path,
                        new FileStreamOptions
                        {
                            Mode = FileMode.CreateNew,
                            Access = FileAccess.Write,
                            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                        }
                    );
                    stream.Write(created);
                }
                var bytes = File.ReadAllBytes(path);
                if (
                    bytes.Length != 32
                    || File.GetUnixFileMode(path) != (UnixFileMode.UserRead | UnixFileMode.UserWrite)
                )
                {
                    throw new GrantKeyException(true);
                }
                return key = bytes;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new GrantKeyException(false);
            }
        }
    }
}

// The key file cannot be used. Unreadable means it exists but is the wrong size or mode, so a person must look at it.
// Otherwise there is nowhere safe to keep it. Each vault turns this into the error code of its own feature.
internal sealed class GrantKeyException(bool unreadable) : Exception("The grant key cannot be used.")
{
    public bool Unreadable { get; } = unreadable;
}
