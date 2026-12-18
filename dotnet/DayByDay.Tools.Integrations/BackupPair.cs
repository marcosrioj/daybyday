using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DayByDay.Tools.Integrations;

internal sealed class BackupPair
{
    internal const int MaxSize = 128 * 1024 * 1024;
    private readonly byte[] encrypted;
    private readonly byte[] manifest;
    private readonly Guid id;

    private BackupPair(Guid id, byte[] encrypted, byte[] manifest)
    {
        this.id = id;
        this.encrypted = encrypted;
        this.manifest = manifest;
    }

    internal IEnumerable<(string Name, ReadOnlyMemory<byte> Data)> Parts()
    {
        yield return ($"{id:D}.age", encrypted);
        yield return ($"{id:D}.json", manifest);
    }

    internal static async Task<BackupPair> OpenAsync(string home, Guid id, CancellationToken ct)
    {
        var config = JsonElement.Parse(await ReadAsync(home, "config.json", 65536, ct), ProviderHttp.Strict);
        var folder = config.Required("backups");
        var key = Encoding.ASCII.GetString(
            await ReadAsync(Path.Combine(home, "app"), "verify.pem", 4096, ct)
        );
        var recipient = config.Required("recipient");
        var wrapper = await ReadAsync(folder, $"{id:D}.json", 8191, ct);
        var ciphertext = await ReadAsync(folder, $"{id:D}.age", MaxSize, ct);
        return Verify(id, key, recipient.Trim(), wrapper, ciphertext);
    }

    internal static async Task<string> ReadKitSignerAsync(string kit, CancellationToken ct)
    {
        var pem = await ReadAsync(kit, "verify.pem", 4096, ct);
        var pin = await ReadAsync(kit, "verify.sha256", 128, ct);
        if (Convert.ToHexStringLower(SHA256.HashData(pem)) != Encoding.ASCII.GetString(pin).Trim())
        {
            throw new ProviderError("invalid_kit");
        }

        return Encoding.ASCII.GetString(pem);
    }

    internal async Task<string> StageAsync(CancellationToken ct)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        var source = Directory.CreateTempSubdirectory("daybyday-recovery-");
        foreach (var (name, bytes) in Parts())
        {
            await using var target = new FileStream(
                Path.Combine(source.FullName, name),
                new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.Write,
                    Share = FileShare.None,
                    UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                }
            );
            await target.WriteAsync(bytes, ct);
            target.Flush(true);
        }
        return source.FullName;
    }

    internal static BackupPair Verify(
        Guid id,
        string keyPem,
        string? recipient,
        byte[] wrapper,
        byte[] ciphertext
    )
    {
        using var signer = ECDsa.Create();
        signer.ImportFromPem(keyPem);
        var document = JsonElement.Parse(wrapper, ProviderHttp.Strict);
        var payload = document.GetProperty("payload").GetBytesFromBase64();
        var signature = document.GetProperty("signature").GetBytesFromBase64();
        if (
            document.EnumerateObject().Count() != 2
            || signer.KeySize != 256
            || !signer.VerifyData(
                payload,
                signature,
                HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence
            )
        )
        {
            throw new ProviderError("bad_signature");
        }

        var data = JsonElement.Parse(payload, ProviderHttp.Strict);
        if (
            data.Required("id") != id.ToString("D")
            || data.GetProperty("format").GetInt32() != 1
            || data.GetProperty("size").GetInt32() != ciphertext.Length
            || !ciphertext.AsSpan().StartsWith("age-encryption.org/v1\n"u8)
            || (recipient != null && data.Required("keyId") != recipient)
            || data.Required("sha256") != Convert.ToHexStringLower(SHA256.HashData(ciphertext))
        )
        {
            throw new ProviderError("invalid_backup");
        }

        return new(id, ciphertext, wrapper);
    }

    private static async Task<byte[]> ReadAsync(string directory, string name, int max, CancellationToken ct)
    {
        if (!Path.IsPathFullyQualified(directory) || Path.GetFullPath(directory) != directory)
        {
            throw new ProviderError("invalid_path");
        }

        for (var current = new DirectoryInfo(directory); current != null; current = current.Parent)
        {
            if (current.LinkTarget != null)
            {
                throw new ProviderError("invalid_path");
            }
        }

        var info = new FileInfo(Path.Combine(directory, name));
        if (info.LinkTarget != null || info.Length < 1 || info.Length > max)
        {
            throw new ProviderError("invalid_file");
        }

        await using var stream = info.OpenRead();
        if (!stream.CanSeek || stream.Length != info.Length)
        {
            throw new ProviderError("invalid_file");
        }

        var bytes = new byte[(int)info.Length];
        await stream.ReadExactlyAsync(bytes, ct);
        if (stream.ReadByte() != -1)
        {
            throw new ProviderError("invalid_file");
        }

        return bytes;
    }
}
