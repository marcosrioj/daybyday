using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Models.Operations.Dtos.Backup;
using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Archive;

namespace DayByDay.Operations.Business.Backup.Persistence;

// A user keeps up to MaxStored archives in the object store, each under its own prefix: the data first, then a small index
// whose arrival commits the archive. An archive without its index is a partial write and is never listed. The default
// limit is the page limit, and a member may be held lower. A member who is at the limit loses their oldest other
// archive when a restore needs room for its safety copy (rotates).
internal sealed class BackupFiles(
    IObjectStore store,
    Guid userId,
    TimeProvider clock,
    int stored = BackupFiles.MaxStored,
    bool rotates = false
)
{
    internal const int MaxStored = 100;
    internal const string DataName = "backup.daybyday.json";
    internal const string IndexName = "summary.json";

    private sealed record Entry(BackupDto Summary, string Digest);

    public async Task<BackupPageDto> List(int offset, int limit, CancellationToken ct)
    {
        if (offset < 0 || limit is < 1 or > MaxStored)
        {
            throw new ApiErrorException("invalid_input");
        }
        var rows = (await Summaries(await Ids(ct), ct))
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

    private string Prefix => BackupKeys.Prefix(userId);

    private string Folder(Guid id) => BackupKeys.Folder(userId, id);

    private async Task<BackupDto[]> Summaries(IEnumerable<Guid> ids, CancellationToken ct) =>
        (await Task.WhenAll(ids.Select(async id => (await ReadIndex(id, ct)).Summary))).ToArray();

    private async Task<IDisposable?> Writing(CancellationToken ct)
    {
        if (!rotates)
        {
            return null;
        }
        var writer = Writers.GetOrAdd(Prefix, _ => new SemaphoreSlim(1, 1));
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
        if ((await Ids(ct)).Length >= stored)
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
        var ids = await Ids(ct);
        if (ids.Length < stored)
        {
            return (await Publish(snapshot, data, "safety", ct), null);
        }
        var oldest = rotates
            ? (await Summaries(ids.Where(id => id != restoring), ct))
                .OrderBy(row => row.SavedUtc)
                .ThenBy(row => row.Id)
                .Select(row => (Guid?)row.Id)
                .FirstOrDefault()
            : null;
        if (oldest is not { } victim)
        {
            throw new ApiErrorException("backup_limit", 409);
        }
        // The new copy is saved first and the oldest is deleted only after it, so a failed save loses nothing.
        var id = await Publish(snapshot, data, "safety", ct);
        await store.DeletePrefix(Folder(victim), ct);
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
        try
        {
            await store.Put(Folder(id) + DataName, data, "application/octet-stream", ct);
            ct.ThrowIfCancellationRequested();
            // The index is the commit point. The upload never supplies a file name.
            await store.Put(
                Folder(id) + IndexName,
                JsonSerializer.SerializeToUtf8Bytes(entry),
                "application/json",
                ct
            );
            return id;
        }
        catch
        {
            try
            {
                await store.DeletePrefix(Folder(id), CancellationToken.None);
            }
            catch (ApiErrorException)
            {
                // The provider is unavailable. The partial archive is never listed and the storage check removes it.
            }
            throw;
        }
    }

    public async Task<BackupDownload> Download(Guid id, CancellationToken ct)
    {
        var entry = await ReadIndex(id, ct);
        var content = await Verified(entry, ct);
        var name =
            $"daybyday-{entry.Summary.CreatedUtc:yyyyMMdd-HHmmss}-{id.ToString("N")[..8]}.daybyday.json";
        return new BackupDownload(new MemoryStream(content, writable: false), name);
    }

    public async Task<BackupSnapshot> Load(Guid id, CancellationToken ct) =>
        BackupArchive.Decode(await Verified(await ReadIndex(id, ct), ct));

    // The archives that were committed: those whose index exists.
    private async Task<Guid[]> Ids(CancellationToken ct) =>
        (await store.List(Prefix, ct))
            .Select(item => item.Key[Prefix.Length..].Split('/'))
            .Where(parts => parts is [var folder, IndexName] && Guid.TryParseExact(folder, "N", out _))
            .Select(parts => Guid.ParseExact(parts[0], "N"))
            .ToArray();

    private async Task<Entry> ReadIndex(Guid id, CancellationToken ct)
    {
        var bytes = await store.Get(Folder(id) + IndexName, ct)
            ?? throw new ApiErrorException("backup_missing", 404);
        if (bytes.Length > 4096)
        {
            throw Unavailable();
        }
        try
        {
            var entry = JsonSerializer.Deserialize<Entry>(bytes);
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

    private async Task<byte[]> Verified(Entry entry, CancellationToken ct)
    {
        var data = await store.Get(Folder(entry.Summary.Id) + DataName, ct) ?? throw Unavailable();
        if (
            data.Length != entry.Summary.SizeBytes
            || Convert.ToHexString(SHA256.HashData(data)) != entry.Digest
        )
        {
            throw BackupArchive.Invalid();
        }
        return data;
    }

    internal static ApiErrorException Unavailable() => new("backup_unavailable", 503);
}
