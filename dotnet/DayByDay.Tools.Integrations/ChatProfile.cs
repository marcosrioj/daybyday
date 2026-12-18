using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Konscious.Security.Cryptography;

namespace DayByDay.Tools.Integrations;

internal sealed class ChatProfile
{
    public Guid HostId { get; init; } = Guid.NewGuid();
    public string Client { get; set; } = Authorization.Dynamic;
    public string? Subject { get; set; }
    public PlanReceipt? Last { get; set; }
}

// This isolated registration is local to the CLI. No OAuth credentials are persisted.
internal sealed class ChatStore : IDisposable
{
    private readonly FileStream lease;
    private readonly string filename;
    private byte[] key = [];
    private byte[] salt = [];
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public ChatStore(string home)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        var folder = Directory.CreateDirectory(
            Path.Combine(home, "providers"),
            Private | UnixFileMode.UserExecute
        );
        if (folder.LinkTarget != null || folder.UnixFileMode != (Private | UnixFileMode.UserExecute))
        {
            throw new ProviderError("invalid_path");
        }

        filename = Path.Combine(folder.FullName, "registration");
        lease = new FileStream(
            filename + ".lock",
            new FileStreamOptions
            {
                Mode = FileMode.OpenOrCreate,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                UnixCreateMode = Private,
            }
        );
    }

    public async Task<ChatProfile> OpenAsync(string phrase)
    {
        if (phrase.Length < 16)
        {
            throw new ProviderError("short_passphrase");
        }

        var info = new FileInfo(filename);
        if (info.LinkTarget != null || (info.Exists && info.Length is < 44 or > 65536))
        {
            throw new ProviderError("invalid_file");
        }

        var stored = info.Exists ? await File.ReadAllBytesAsync(filename) : null;
        salt = stored == null ? RandomNumberGenerator.GetBytes(16) : stored[..16];
        byte[] password = Encoding.UTF8.GetBytes(phrase);
        try
        {
            using var kdf = new Argon2id(password)
            {
                Salt = salt,
                MemorySize = 65536,
                DegreeOfParallelism = 1,
                Iterations = 3,
            };
            key = await kdf.GetBytesAsync(32);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
        }
        if (stored == null)
        {
            var profile = new ChatProfile();
            await SaveAsync(profile);
            return profile;
        }
        using var aes = new AesGcm(key, 16);
        var data = new byte[stored.Length - 44];
        try
        {
            aes.Decrypt(
                stored.AsSpan(16, 12),
                stored.AsSpan(44),
                stored.AsSpan(28, 16),
                data,
                "daybyday:chat:registration:v1"u8
            );
            return JsonSerializer.Deserialize<ChatProfile>(data) ?? throw new ProviderError("invalid_file");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(data);
        }
    }

    public async Task SaveAsync(ChatProfile profile)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        using var aes = new AesGcm(key, 16);
        var data = JsonSerializer.SerializeToUtf8Bytes(profile);
        byte[] encrypted = new byte[data.Length + 44];
        salt.CopyTo(encrypted, 0);
        RandomNumberGenerator.Fill(encrypted.AsSpan(16, 12));
        try
        {
            aes.Encrypt(
                encrypted.AsSpan(16, 12),
                data,
                encrypted.AsSpan(44),
                encrypted.AsSpan(28, 16),
                "daybyday:chat:registration:v1"u8
            );
        }
        finally
        {
            CryptographicOperations.ZeroMemory(data);
        }
        var temp = filename + "." + Guid.NewGuid().ToString("N");
        await using (
            var writer = new FileStream(
                temp,
                new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.Write,
                    UnixCreateMode = Private,
                    Share = FileShare.None,
                }
            )
        )
        {
            await writer.WriteAsync(encrypted);
            writer.Flush(flushToDisk: true);
        }
        File.Move(temp, filename, true);
    }

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(key);
        lease.Dispose();
    }
}
