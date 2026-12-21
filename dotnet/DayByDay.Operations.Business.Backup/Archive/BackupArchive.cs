using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Entities;

namespace DayByDay.Operations.Business.Backup.Archive;

public static class BackupArchive
{
    public const int MaxBytes = 32 * 1024 * 1024;
    private const string Format = "daybyday";

    // Version 4 adds tasks, events, attachments and history. Version 3 added settings. Versions 1 to 3 stay readable.
    private const int Version = 4;

    private sealed record Envelope<T>(string Format, int Version, string Sha256, T Data);

    private sealed record LegacyData(
        DateTimeOffset CreatedUtc,
        JsonElement Routines,
        JsonElement Runs,
        ActivityEntry[] Activity,
        QuestionEntry[] Questions,
        Tag[] Tags,
        QuestionTag[] QuestionTags
    );

    public static byte[] Encode(BackupSnapshot snapshot)
    {
        SnapshotRules.Validate(snapshot);
        var envelope = new Envelope<BackupSnapshot>(Format, Version, Checksum(snapshot), snapshot);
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
            var envelope = JsonSerializer.Deserialize<Envelope<JsonElement>>(bytes, ArchiveJson.File);
            if (envelope is not { Format: Format, Sha256.Length: 64, Data.ValueKind: JsonValueKind.Object })
            {
                throw Invalid();
            }

            var snapshot = envelope.Version switch
            {
                Version => envelope.Data.Deserialize<BackupSnapshot>(ArchiveJson.File) ?? throw Invalid(),
                3 => ReadVersion3(envelope),
                2 => ReadVersion2(envelope),
                1 => ReadLegacy(envelope),
                _ => throw Invalid(),
            };
            SnapshotRules.Validate(snapshot);
            if (envelope.Version == Version && envelope.Sha256 != Checksum(snapshot))
            {
                throw Invalid();
            }
            return snapshot;
        }
        catch (JsonException)
        {
            throw Invalid();
        }
    }

    // v3 had settings but no planning data or question history.
    private static BackupSnapshot ReadVersion3(Envelope<JsonElement> envelope)
    {
        var data = envelope.Data.Deserialize<SnapshotV3>(ArchiveJson.File) ?? throw Invalid();
        if (envelope.Sha256 != Checksum(data))
        {
            throw Invalid();
        }
        return new BackupSnapshot(
            data.CreatedUtc,
            data.Activity,
            data.Questions,
            data.Tags,
            data.QuestionTags,
            data.Settings
        );
    }

    // v2 had the same records without settings. Its checksum covers exactly those five columns.
    private static BackupSnapshot ReadVersion2(Envelope<JsonElement> envelope)
    {
        var data = envelope.Data.Deserialize<SnapshotV2>(ArchiveJson.File) ?? throw Invalid();
        if (envelope.Sha256 != Checksum(data))
        {
            throw Invalid();
        }
        return new BackupSnapshot(
            data.CreatedUtc,
            data.Activity,
            data.Questions,
            data.Tags,
            data.QuestionTags
        );
    }

    // v1 wrote the normalized payload directly into the envelope. Check all of its original
    // bytes, including retired collections, before projecting the four supported tables.
    private static BackupSnapshot ReadLegacy(Envelope<JsonElement> envelope)
    {
        var bytes = Encoding.UTF8.GetBytes(envelope.Data.GetRawText());
        if (envelope.Sha256 != Convert.ToHexString(SHA256.HashData(bytes)))
        {
            throw Invalid();
        }
        var data = JsonSerializer.Deserialize<LegacyData>(bytes, ArchiveJson.File);
        if (data is not { Routines.ValueKind: JsonValueKind.Array, Runs.ValueKind: JsonValueKind.Array })
        {
            throw Invalid();
        }
        return new BackupSnapshot(
            data.CreatedUtc,
            data.Activity,
            data.Questions,
            data.Tags,
            data.QuestionTags
        );
    }

    // A digest of the normalized data detects accidental edits. It cannot authenticate a file.
    private static string Checksum<T>(T snapshot)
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
