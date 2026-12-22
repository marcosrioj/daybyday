using System.Collections.Concurrent;
using DayByDay.Common.Infrastructure.Storage.Abstractions;

namespace DayByDay.Common.Infrastructure.Storage.Memory;

// A store that lives in the process. Tests and the demo use it. Nothing survives a restart.
public sealed class MemoryObjectStore(TimeProvider? clock = null) : IObjectStore
{
    private readonly ConcurrentDictionary<string, (byte[] Content, DateTimeOffset Modified)> items = new();
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    public int Calls { get; private set; }

    // A test sets it to make every operation fail like an unreachable provider.
    public bool Down { get; set; }

    private void Touch()
    {
        Calls++;
        if (Down)
        {
            throw new Common.Infrastructure.ApiErrorHandling.Exception.ApiErrorException(
                "storage_unavailable",
                503
            );
        }
    }

    public Task Put(string key, ReadOnlyMemory<byte> content, string? contentType, CancellationToken ct)
    {
        Touch();
        items[ObjectKeys.Checked(key)] = (content.ToArray(), time.GetUtcNow());
        return Task.CompletedTask;
    }

    public Task<byte[]?> Get(string key, CancellationToken ct)
    {
        Touch();
        return Task.FromResult(
            items.TryGetValue(ObjectKeys.Checked(key), out var item) ? (byte[]?)item.Content.ToArray() : null
        );
    }

    public Task<bool> Exists(string key, CancellationToken ct)
    {
        Touch();
        return Task.FromResult(items.ContainsKey(ObjectKeys.Checked(key)));
    }

    public Task Delete(string key, CancellationToken ct)
    {
        Touch();
        items.TryRemove(ObjectKeys.Checked(key), out _);
        return Task.CompletedTask;
    }

    public Task<StoredObject[]> List(string prefix, CancellationToken ct)
    {
        Touch();
        ObjectKeys.CheckedPrefix(prefix);
        return Task.FromResult(
            items
                .Where(item => item.Key.StartsWith(prefix, StringComparison.Ordinal))
                .OrderBy(item => item.Key, StringComparer.Ordinal)
                .Select(item => new StoredObject(item.Key, item.Value.Content.Length, item.Value.Modified))
                .ToArray()
        );
    }

    public Task<int> DeletePrefix(string prefix, CancellationToken ct)
    {
        Touch();
        ObjectKeys.CheckedPrefix(prefix);
        var removed = 0;
        foreach (var key in items.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)))
        {
            if (items.TryRemove(key, out _))
            {
                removed++;
            }
        }
        return Task.FromResult(removed);
    }

    public Task<StorageStatus> Status(CancellationToken ct) =>
        Task.FromResult(
            new StorageStatus("memory", "process memory", "memory", !Down, Down ? "unreachable" : null)
        );
}
