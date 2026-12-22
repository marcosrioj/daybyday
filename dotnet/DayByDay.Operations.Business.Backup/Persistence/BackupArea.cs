using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Operations.Business.Backup.Persistence;

// Reports and tidies the archives for the Admin page. An archive is committed when its index exists. Files of an archive
// that never got its index, such as a save cut short, and any file that is not part of an archive are unreferenced.
internal sealed class BackupArea(IObjectStore store) : IStorageArea
{
    public string Name => "backups";

    public async Task<StorageAreaReport> Report(CancellationToken ct)
    {
        var items = await store.List(BackupKeys.Root, ct);
        var loose = Loose(items);
        return new StorageAreaReport(Name, items.Length, items.Sum(item => item.Size), 0, 0, loose.Length);
    }

    // Nothing waits outside the store. Archives were always files, and the one-time import copies them.
    public Task<int> Move(CancellationToken ct) => Task.FromResult(0);

    public async Task<int> Sweep(CancellationToken ct)
    {
        var loose = Loose(await store.List(BackupKeys.Root, ct));
        foreach (var key in loose)
        {
            await store.Delete(key, ct);
        }
        return loose.Length;
    }

    private static string[] Loose(StoredObject[] items)
    {
        var committed = items
            .Select(item => item.Key.Split('/'))
            .Where(parts => parts is [_, _, _, BackupFiles.IndexName])
            .Select(parts => string.Join('/', parts[..3]))
            .ToHashSet(StringComparer.Ordinal);
        return items
            .Select(item => item.Key)
            .Where(key =>
            {
                var parts = key.Split('/');
                return !(
                    parts is [_, _, _, BackupFiles.DataName or BackupFiles.IndexName]
                    && committed.Contains(string.Join('/', parts[..3]))
                );
            })
            .ToArray();
    }
}
