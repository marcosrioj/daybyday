using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Operations.Business.Backup.Archive;

public static class BackupArchive
{
    public const int MaxBytes = 32 * 1024 * 1024;
    private const string Format = "daybyday";
    private const int Version = 1;

    private sealed record Envelope(string Format, int Version, string Sha256, BackupSnapshot Data);

    public static byte[] Encode(BackupSnapshot snapshot)
    {
        SnapshotRules.Validate(snapshot);
        var envelope = new Envelope(Format, Version, Checksum(snapshot), snapshot);
        using var output = new LimitedStream();
        JsonSerializer.Serialize(output, envelope, ArchiveJson.File);
        return output.ToArray();
    }

    public static BackupSnapshot Decode(byte[] bytes)
    {
        if (bytes.Length > MaxBytes)
        {
            throw TooLarge();
        }
        try
        {
            var envelope = JsonSerializer.Deserialize<Envelope>(bytes, ArchiveJson.File);
            if (envelope is not { Format: Format, Version: Version, Sha256.Length: 64 })
            {
                throw Invalid();
            }

            SnapshotRules.Validate(envelope.Data);
            if (envelope.Sha256 != Checksum(envelope.Data))
            {
                throw Invalid();
            }
            return envelope.Data;
        }
        catch (JsonException)
        {
            throw Invalid();
        }
    }

    // A digest of the normalized data detects accidental edits. It cannot authenticate a file.
    private static string Checksum(BackupSnapshot snapshot)
    {
        using var payload = new LimitedStream();
        JsonSerializer.Serialize(payload, snapshot, ArchiveJson.File);
        var bytes = payload.GetBuffer().AsSpan(0, (int)payload.Length);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    internal static ApiErrorException Invalid() => new("invalid_backup", 422);

    private static ApiErrorException TooLarge() => new("backup_too_large", 413);

    private sealed class LimitedStream : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            CheckLength(count);
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            CheckLength(buffer.Length);
            base.Write(buffer);
        }

        private void CheckLength(int count)
        {
            if (Length + count > MaxBytes)
            {
                throw TooLarge();
            }
        }
    }
}
