using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Operations.Dtos.Backup;
using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Archive;

namespace DayByDay.Operations.Business.Backup.Persistence;

// A user keeps up to MaxStored archives. The default is the page limit, and a member may be held lower. A member who is
// at the limit loses their oldest other archive when a restore needs room for its safety copy (rotates).
internal sealed class BackupFiles(
    string root,
    TimeProvider clock,
    int stored = BackupFiles.MaxStored,
    bool rotates = false
)
{
    internal const int MaxStored = 100;
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PrivateDirectory = PrivateFile | UnixFileMode.UserExecute;
    private const string DataName = "backup.daybyday.json";
    private const string IndexName = "summary.json";

    private sealed record Entry(BackupDto Summary, string Digest);

    public BackupPageDto List(int offset, int limit)
    {
        if (offset < 0 || limit is < 1 or > MaxStored)
        {
            throw new ApiErrorException("invalid_input");
        }
        var rows = Ids()
            .Select(id => ReadIndex(id).Summary)
            .OrderByDescending(row => row.SavedUtc)
            .ThenByDescending(row => row.Id)
            .ToArray();
        var page = rows.Skip(offset).Take(limit).ToArray();
        return new BackupPageDto(page, offset + page.Length < rows.Length, rows.Length, stored, rotates);
    }

    // A member's archives are counted and published under a lock of their own folder, so two saves at once can never
    // pass the limit, whatever calls them. The owner is never limited this way and pays no lock. The backup gate already
    // allows one save at a time for a user, so this is the second guard.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Writers = new();

    private async Task<IDisposable?> Writing(CancellationToken ct)
    {
        if (!rotates)
        {
            return null;
        }
        var writer = Writers.GetOrAdd(root, _ => new SemaphoreSlim(1, 1));
        await writer.WaitAsync(ct);
        return new Release(writer);
    }

    private sealed class Release(SemaphoreSlim writer) : IDisposable
    {
        private SemaphoreSlim? held = writer;

        public void Dispose() => Interlocked.Exchange(ref held, null)?.Release();
    }

    public async Task<Guid> Save(BackupSnapshot snapshot, byte[] data, string source, CancellationToken ct)
    {
        using var writing = await Writing(ct);
        if (Ids().Count() >= stored)
        {
            throw new ApiErrorException("backup_limit", 409);
        }
        return await Publish(snapshot, data, source, ct);
    }

    // The safety copy of a restore. A member at the limit loses their oldest archive other than the one being restored,
    // and never anybody else's, because this folder holds only their own. The oldest is set aside first and deleted only
    // after the copy is saved, so a failed save loses nothing. The deleted ID is returned.
    public async Task<(Guid Id, Guid? Deleted)> SaveSafety(
        BackupSnapshot snapshot,
        byte[] data,
        Guid restoring,
        CancellationToken ct
    )
    {
        using var writing = await Writing(ct);
        var ids = Ids().ToArray();
        if (ids.Length < stored)
        {
            return (await Publish(snapshot, data, "safety", ct), null);
        }
        var oldest = rotates
            ? ids.Where(id => id != restoring)
                .Select(id => ReadIndex(id).Summary)
                .OrderBy(row => row.SavedUtc)
                .ThenBy(row => row.Id)
                .Select(row => (Guid?)row.Id)
                .FirstOrDefault()
            : null;
        if (oldest is not { } victim)
        {
            throw new ApiErrorException("backup_limit", 409);
        }
        var aside = Path.Combine(root, ".removing-" + victim.ToString("N"));
        CheckDirectory(Folder(victim));
        Directory.Move(Folder(victim), aside);
        Guid id;
        try
        {
            id = await Publish(snapshot, data, "safety", ct);
        }
        catch
        {
            Directory.Move(aside, Folder(victim));
            throw;
        }
        Directory.Delete(aside, recursive: true);
        return (id, victim);
    }

    private async Task<Guid> Publish(
        BackupSnapshot snapshot,
        byte[] data,
        string source,
        CancellationToken ct
    )
    {
        var id = Guid.NewGuid();
        var summary = new BackupDto(
            id,
            snapshot.CreatedUtc,
            clock.GetUtcNow(),
            data.Length,
            source,
            snapshot.Questions.Length,
            snapshot.Tags.Length,
            snapshot.Activity.Length,
            snapshot.Settings != null
        );
        var entry = new Entry(summary, Convert.ToHexString(SHA256.HashData(data)));
        var staging = Path.Combine(root, "." + id.ToString("N"));
        if (OperatingSystem.IsWindows())
        {
            throw Unavailable();
        }
        Directory.CreateDirectory(staging, PrivateDirectory);
        try
        {
            await Write(Path.Combine(staging, DataName), data, ct);
            await Write(Path.Combine(staging, IndexName), JsonSerializer.SerializeToUtf8Bytes(entry), ct);
            ct.ThrowIfCancellationRequested();
            // Publish the data and its index together. The upload never supplies a file name.
            Directory.Move(staging, Folder(id));
            return id;
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                File.Delete(Path.Combine(staging, DataName));
                File.Delete(Path.Combine(staging, IndexName));
                Directory.Delete(staging);
            }
        }
    }

    public async Task<BackupDownload> Download(Guid id, CancellationToken ct)
    {
        var entry = ReadIndex(id);
        var content = await OpenVerified(entry, ct);
        var name =
            $"daybyday-{entry.Summary.CreatedUtc:yyyyMMdd-HHmmss}-{id.ToString("N")[..8]}.daybyday.json";
        return new BackupDownload(content, name);
    }

    public async Task<BackupSnapshot> Load(Guid id, CancellationToken ct)
    {
        var entry = ReadIndex(id);
        await using var stream = await OpenVerified(entry, ct);
        var bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes, ct);
        return BackupArchive.Decode(bytes);
    }

    private string Folder(Guid id) => Path.Combine(root, id.ToString("N"));

    private IEnumerable<Guid> Ids()
    {
        CheckDirectory(root);
        foreach (var folder in Directory.EnumerateDirectories(root))
        {
            if (Guid.TryParseExact(Path.GetFileName(folder), "N", out var id))
            {
                yield return id;
            }
        }
    }

    private Entry ReadIndex(Guid id)
    {
        CheckDirectory(root);
        var folder = Folder(id);
        if (!Directory.Exists(folder))
        {
            throw new ApiErrorException("backup_missing", 404);
        }
        CheckDirectory(folder);
        using var index = OpenPrivate(Path.Combine(folder, IndexName), 4096);
        try
        {
            var entry = JsonSerializer.Deserialize<Entry>(index);
            if (
                entry?.Summary is not { SizeBytes: > 0 and <= BackupArchive.MaxBytes } summary
                || summary.Id != id
                || summary.Source is not ("manual" or "upload" or "safety")
                || entry.Digest is not { Length: 64 }
            )
            {
                throw Unavailable();
            }
            return entry;
        }
        catch (JsonException)
        {
            throw Unavailable();
        }
    }

    private async Task<FileStream> OpenVerified(Entry entry, CancellationToken ct)
    {
        var path = Path.Combine(Folder(entry.Summary.Id), DataName);
        var stream = OpenPrivate(path, BackupArchive.MaxBytes);
        try
        {
            if (
                stream.Length != entry.Summary.SizeBytes
                || Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)) != entry.Digest
            )
            {
                throw BackupArchive.Invalid();
            }
            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    private static void CheckDirectory(string path)
    {
        if (
            OperatingSystem.IsWindows()
            || !Directory.Exists(path)
            || new DirectoryInfo(path).LinkTarget != null
            || File.GetUnixFileMode(path) != PrivateDirectory
        )
        {
            throw Unavailable();
        }
    }

    private static FileStream OpenPrivate(string path, int maxLength)
    {
        var file = new FileInfo(path);
        if (
            OperatingSystem.IsWindows()
            || !file.Exists
            || file.LinkTarget != null
            || file.UnixFileMode != PrivateFile
            || file.Length < 1
            || file.Length > maxLength
        )
        {
            throw Unavailable();
        }
        return File.OpenRead(path);
    }

    private static async Task Write(string path, byte[] data, CancellationToken ct)
    {
        if (OperatingSystem.IsWindows())
        {
            throw Unavailable();
        }
        await using var output = new FileStream(
            path,
            new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                UnixCreateMode = PrivateFile,
                Options = FileOptions.Asynchronous,
            }
        );
        await output.WriteAsync(data, ct);
        output.Flush(flushToDisk: true);
    }

    internal static ApiErrorException Unavailable() => new("backup_unavailable", 503);
}
