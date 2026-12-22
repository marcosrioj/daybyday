using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;

namespace DayByDay.Common.Infrastructure.Storage.Memory;

// Stands in when the installation has no storage keys, so the host still starts and says why a file cannot be kept.
public sealed class UnavailableObjectStore : IObjectStore
{
    private static ApiErrorException Unavailable() => new("storage_unavailable", 503);

    public Task Put(string key, ReadOnlyMemory<byte> content, string? contentType, CancellationToken ct) =>
        throw Unavailable();

    public Task<byte[]?> Get(string key, CancellationToken ct) => throw Unavailable();

    public Task<bool> Exists(string key, CancellationToken ct) => throw Unavailable();

    public Task Delete(string key, CancellationToken ct) => throw Unavailable();

    public Task<StoredObject[]> List(string prefix, CancellationToken ct) => throw Unavailable();

    public Task<int> DeletePrefix(string prefix, CancellationToken ct) => throw Unavailable();

    public Task<StorageStatus> Status(CancellationToken ct) =>
        Task.FromResult(new StorageStatus("none", "not configured", "", false, "not_configured"));
}
