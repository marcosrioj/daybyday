namespace DayByDay.Common.Infrastructure.Storage.Abstractions;

// One stored file as the store reports it. The key never carries a bucket or a host.
public sealed record StoredObject(string Key, long Size, DateTimeOffset ModifiedUtc);

// What an admin can check without a secret: where the files live and whether the store answers.
public sealed record StorageStatus(
    string Provider,
    string Location,
    string Bucket,
    bool Reachable,
    string? Problem
);

// A private, key-addressed place for files, written to be moved between providers. The S3 implementation serves MinIO and
// Amazon S3, and any store that speaks the S3 API. Another provider only has to implement these seven operations.
// Every key is relative and is checked by ObjectKeys. A write replaces the whole object or fails.
public interface IObjectStore
{
    Task Put(string key, ReadOnlyMemory<byte> content, string? contentType, CancellationToken ct);

    // The bytes, or null when the object does not exist.
    Task<byte[]?> Get(string key, CancellationToken ct);

    Task<bool> Exists(string key, CancellationToken ct);

    // Removes one object. A missing object is already gone.
    Task Delete(string key, CancellationToken ct);

    // Every object whose key starts with the prefix, in key order. The prefix ends with a slash.
    Task<StoredObject[]> List(string prefix, CancellationToken ct);

    // Removes every object under the prefix and returns how many were removed.
    Task<int> DeletePrefix(string prefix, CancellationToken ct);

    Task<StorageStatus> Status(CancellationToken ct);
}
