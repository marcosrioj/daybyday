using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Models.Operations.Dtos.Backup;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Operations.Business.Backup.Persistence;

// A user keeps up to MaxStored archives in the object store, each under its own prefix: the data first, then a small index
// whose arrival commits the archive. An archive without its index is a partial write and is never listed. The default
// limit is the page limit, and an admin may set a lower one.
// The data is encrypted in the store. The index is not, because it holds only counts. Its size and digest are those of the
// archive that a person downloads.
internal sealed class BackupFiles(
    IObjectStore store,
    IFileVault vault,
    Guid userId,
    TimeProvider clock,
    int stored = BackupFiles.MaxStored
)
{
    internal const int MaxStored = 100;
    internal const string DataName = "backup.daybyday.json";
    internal const string IndexName = "summary.json";

    private sealed record Entry(BackupDto Summary, string Digest);

    // How many archives this user may keep.
    public int Limit => stored;

    public async Task<BackupDto[]> All(CancellationToken ct) => await Summaries(await Ids(ct), ct);

    // A user's archives are counted and published under a lock of their own folder, so two saves at once can never pass
    // the limit, whatever calls them. The backup gate already allows one save at a time for a user, so this is the
    // second guard.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Writers = new();

    private string Prefix => BackupKeys.Prefix(userId);

    private string Folder(Guid id) => BackupKeys.Folder(userId, id);

    private async Task<BackupDto[]> Summaries(IEnumerable<Guid> ids, CancellationToken ct) =>
        (await Task.WhenAll(ids.Select(async id => (await ReadIndex(id, ct)).Summary))).ToArray();

    private async Task<IDisposable> Writing(CancellationToken ct)
    {
        var writer = Writers.GetOrAdd(Prefix, _ => new SemaphoreSlim(1, 1));
        await writer.WaitAsync(ct);
        return new Release(writer);
    }

    private sealed class Release(SemaphoreSlim writer) : IDisposable
    {
        private SemaphoreSlim? held = writer;

        public void Dispose() => Interlocked.Exchange(ref held, null)?.Release();
    }

    // Saves an archive. At the limit it is refused, unless the caller names one that may go to make room. That one is
    // deleted only after the new one is saved, so a failed save loses nothing. This folder holds only the user's own.
    public async Task<Guid> Save(
        BackupSnapshot snapshot,
        byte[] data,
        string source,
        CancellationToken ct,
        Func<BackupDto[], Guid?>? room = null
    )
    {
        using var writing = await Writing(ct);
        var ids = await Ids(ct);
        if (ids.Length < stored)
        {
            return await Publish(snapshot, data, source, ct);
        }
        if (room?.Invoke(await Summaries(ids, ct)) is not { } given)
        {
            throw new ApiErrorException("backup_limit", 409);
        }
        var id = await Publish(snapshot, data, source, ct);
        await store.DeletePrefix(Folder(given), ct);
        return id;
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
        var key = Folder(id) + DataName;
        var file = vault.Seal(data, key);
        try
        {
            await store.Put(key, file, "application/octet-stream", ct);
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

    // Encrypts the archives that were saved before archives were encrypted. Every later one already is.
    public async Task SealAll(CancellationToken ct)
    {
        using var writing = await Writing(ct);
        foreach (var id in await Ids(ct))
        {
            var key = Folder(id) + DataName;
            if (await store.Get(key, ct) is { } file && !vault.IsSealed(file))
            {
                await store.Put(key, vault.Seal(file, key), "application/octet-stream", ct);
            }
        }
    }

    // The archive exactly as it was saved. A damaged one is refused.
    public async Task<(BackupDto Summary, byte[] Content)> Read(Guid id, CancellationToken ct)
    {
        var entry = await ReadIndex(id, ct);
        return (entry.Summary, await Verified(entry, ct));
    }

    public async Task<BackupSnapshot> Load(Guid id, CancellationToken ct) =>
        BackupArchive.Decode((await Read(id, ct)).Content);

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
        var key = Folder(entry.Summary.Id) + DataName;
        var file = await store.Get(key, ct) ?? throw Unavailable();
        // An archive from before archives were encrypted is read as it is.
        var data = vault.IsSealed(file) ? vault.Open(file, key) : file;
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
