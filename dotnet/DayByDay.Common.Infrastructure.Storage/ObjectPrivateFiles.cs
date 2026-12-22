using System.Collections.Concurrent;
using DayByDay.Common.Infrastructure.Storage.Abstractions;

namespace DayByDay.Common.Infrastructure.Storage;

// Small private documents over an object store, with the cache that IPrivateFiles describes. A document is cached with
// its value or as absent, and the cache expires after one minute so a file changed by hand is picked up. One lock orders
// the writes of a process, which is also what makes WriteNew exact.
public sealed class ObjectPrivateFiles(IObjectStore store, TimeProvider? clock = null) : IPrivateFiles
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(1);
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, (byte[]? Content, DateTimeOffset At)> cache = new();
    private readonly Lock gate = new();

    private static T Wait<T>(Task<T> task) => task.GetAwaiter().GetResult();

    private static void Wait(Task task) => task.GetAwaiter().GetResult();

    public byte[]? Read(string key)
    {
        ObjectKeys.Checked(key);
        if (cache.TryGetValue(key, out var seen) && time.GetUtcNow() - seen.At < Fresh)
        {
            return seen.Content?.ToArray();
        }
        lock (gate)
        {
            var content = Wait(store.Get(key, CancellationToken.None));
            cache[key] = (content, time.GetUtcNow());
            return content?.ToArray();
        }
    }

    public void Write(string key, byte[] content)
    {
        ObjectKeys.Checked(key);
        lock (gate)
        {
            Wait(store.Put(key, content, "application/octet-stream", CancellationToken.None));
            cache[key] = (content.ToArray(), time.GetUtcNow());
        }
    }

    public bool WriteNew(string key, byte[] content)
    {
        ObjectKeys.Checked(key);
        lock (gate)
        {
            if (Wait(store.Exists(key, CancellationToken.None)))
            {
                return false;
            }
            Wait(store.Put(key, content, "application/octet-stream", CancellationToken.None));
            cache[key] = (content.ToArray(), time.GetUtcNow());
            return true;
        }
    }

    public bool Delete(string key)
    {
        ObjectKeys.Checked(key);
        lock (gate)
        {
            var existed = Wait(store.Exists(key, CancellationToken.None));
            if (existed)
            {
                Wait(store.Delete(key, CancellationToken.None));
            }
            cache[key] = (null, time.GetUtcNow());
            return existed;
        }
    }

    public bool Exists(string key) => Read(key) != null;

    public string[] List(string prefix)
    {
        ObjectKeys.CheckedPrefix(prefix);
        lock (gate)
        {
            return Wait(store.List(prefix, CancellationToken.None)).Select(item => item.Key).ToArray();
        }
    }

    public void DeletePrefix(string prefix)
    {
        ObjectKeys.CheckedPrefix(prefix);
        lock (gate)
        {
            Wait(store.DeletePrefix(prefix, CancellationToken.None));
            foreach (var key in cache.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)))
            {
                cache.TryRemove(key, out _);
            }
        }
    }
}
