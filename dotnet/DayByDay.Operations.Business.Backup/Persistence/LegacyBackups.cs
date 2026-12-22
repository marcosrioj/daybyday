using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Operations.Business.Backup.Persistence;

// A one-time copy of the archives that earlier releases kept in a folder on the host into the object store. The folder is
// only read, so nothing is lost if the copy stops. The owner's archives sat in the folder itself and each member's in
// users/<id>. Every archive is checked against its own digest, copied data first and index last, and read back before the
// next one. A run that stops leaves no archive half listed, and a run again skips what already arrived.
public static class LegacyBackups
{
    public sealed record Result(int Imported, int Skipped, int Failed);

    public static async Task<Result> Import(string root, IObjectStore store, CancellationToken ct)
    {
        int imported = 0,
            skipped = 0,
            failed = 0;
        if (!Directory.Exists(root))
        {
            return new Result(0, 0, 0);
        }
        foreach (var (user, folder) in Folders(root))
        {
            foreach (var archive in Directory.EnumerateDirectories(folder))
            {
                if (!Guid.TryParseExact(Path.GetFileName(archive), "N", out var id))
                {
                    continue;
                }
                try
                {
                    if (await Copy(archive, BackupKeys.Folder(user, id), store, ct))
                    {
                        imported++;
                    }
                    else
                    {
                        skipped++;
                    }
                }
                catch (Exception error)
                    when (error
                            is IOException
                                or UnauthorizedAccessException
                                or JsonException
                                or InvalidDataException
                        || error is Common.Infrastructure.ApiErrorHandling.Exception.ApiErrorException
                    )
                {
                    failed++;
                }
            }
        }
        return new Result(imported, skipped, failed);
    }

    private static IEnumerable<(Guid User, string Folder)> Folders(string root)
    {
        yield return (OwnerUser.OwnerId, root);
        var members = Path.Combine(root, "users");
        if (!Directory.Exists(members))
        {
            yield break;
        }
        foreach (var folder in Directory.EnumerateDirectories(members))
        {
            if (Guid.TryParseExact(Path.GetFileName(folder), "N", out var user))
            {
                yield return (user, folder);
            }
        }
    }

    // False when the archive was already in the store.
    private static async Task<bool> Copy(
        string archive,
        string prefix,
        IObjectStore store,
        CancellationToken ct
    )
    {
        var index = Read(Path.Combine(archive, BackupFiles.IndexName), 4096);
        var data = Read(Path.Combine(archive, BackupFiles.DataName), BackupArchive.MaxBytes);
        using (var document = JsonDocument.Parse(index))
        {
            var summary = document.RootElement.GetProperty("Summary");
            if (
                summary.GetProperty("SizeBytes").GetInt64() != data.Length
                || !string.Equals(
                    document.RootElement.GetProperty("Digest").GetString(),
                    Convert.ToHexString(SHA256.HashData(data)),
                    StringComparison.Ordinal
                )
            )
            {
                throw new InvalidDataException();
            }
        }
        if (await store.Exists(prefix + BackupFiles.IndexName, ct))
        {
            return false;
        }
        await store.Put(prefix + BackupFiles.DataName, data, "application/json", ct);
        await store.Put(prefix + BackupFiles.IndexName, index, "application/json", ct);
        if (
            !(await store.Get(prefix + BackupFiles.DataName, ct))?.AsSpan().SequenceEqual(data) is true
            || !(await store.Get(prefix + BackupFiles.IndexName, ct))?.AsSpan().SequenceEqual(index) is true
        )
        {
            await store.DeletePrefix(prefix, ct);
            throw new InvalidDataException();
        }
        return true;
    }

    private static byte[] Read(string path, int maxLength)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.LinkTarget != null || file.Length < 1 || file.Length > maxLength)
        {
            throw new InvalidDataException();
        }
        return File.ReadAllBytes(path);
    }
}
