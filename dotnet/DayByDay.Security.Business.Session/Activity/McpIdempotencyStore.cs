using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Security.Business.Session.Activity;

// Remembers the result of each keyed create for 24 hours, so a retry returns the original result instead of
// creating a second record. The file is private (mode 0600) and holds keys, request digests and results only.
public sealed class McpIdempotencyStore(string directory, TimeProvider? clock = null)
{
    public const int MaxKeyLength = 128;
    public static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const int MaxEntries = 2000;
    private const int MaxResultLength = 1024 * 1024;
    private const long MaxFileLength = 16 * 1024 * 1024;

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly string path = Path.Combine(directory, "idempotency.json");
    private readonly Lock gate = new();

    // Result is null while the first call is still running, or if it ended without a confirmed outcome.
    public sealed record Entry(
        string Key,
        string Action,
        string Hash,
        string? Result,
        DateTimeOffset CreatedUtc
    );

    private sealed record Content(Entry[] Entries);

    // Replay is true when the key already completed with the same request. Result is the stored reply.
    public sealed record Decision(bool Replay, string? Result);

    private static readonly JsonSerializerOptions FileOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 4,
    };

    public static bool ValidKey(string? key) =>
        key is { Length: >= 1 and <= MaxKeyLength } && key.All(c => c is > ' ' and < '\u007f');

    public Decision Begin(string key, string action, string hash)
    {
        lock (gate)
        {
            var entries = Load();
            var existing = entries.FirstOrDefault(entry => entry.Key == key);
            if (existing != null)
            {
                if (existing.Action != action || existing.Hash != hash)
                {
                    throw new ApiErrorException("idempotency_key_reused", 409);
                }
                return existing.Result is { } result
                    ? new(true, result)
                    : throw new ApiErrorException("idempotency_key_pending", 409);
            }
            entries.Add(new(key, action, hash, null, time.GetUtcNow()));
            Save(entries);
            return new(false, null);
        }
    }

    public void Complete(string key, string result)
    {
        lock (gate)
        {
            var entries = Load();
            var index = entries.FindIndex(entry => entry.Key == key);
            if (index < 0)
            {
                return;
            }
            // A reply too large to store is dropped. A retry then asks the caller to check the record.
            entries[index] = entries[index] with
            {
                Result = result.Length <= MaxResultLength ? result : null,
            };
            Save(entries);
        }
    }

    // Only for a call that certainly changed nothing, such as a rejected request. A retry may reuse the key.
    public void Abandon(string key)
    {
        lock (gate)
        {
            var entries = Load();
            if (entries.RemoveAll(entry => entry.Key == key && entry.Result == null) > 0)
            {
                Save(entries);
            }
        }
    }

    private List<Entry> Load()
    {
        var expiry = time.GetUtcNow() - Retention;
        try
        {
            if (
                OperatingSystem.IsWindows()
                || !File.Exists(path)
                || File.GetUnixFileMode(path) != Private
                || File.ResolveLinkTarget(path, false) != null
                || new FileInfo(path).Length > MaxFileLength
            )
            {
                return [];
            }
            var content = JsonSerializer.Deserialize<Content>(File.ReadAllBytes(path), FileOptions);
            return content?.Entries.Where(entry => entry.CreatedUtc > expiry).ToList() ?? [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private void Save(List<Entry> entries)
    {
        // Keep the newest entries if a client floods the store.
        var kept = entries.OrderByDescending(entry => entry.CreatedUtc).Take(MaxEntries).ToArray();
        var temporary = Path.Combine(directory, Path.GetRandomFileName());
        try
        {
            if (OperatingSystem.IsWindows())
            {
                throw new ApiErrorException("idempotency_unavailable", 503);
            }
            using (
                var output = new FileStream(
                    temporary,
                    new FileStreamOptions
                    {
                        Mode = FileMode.CreateNew,
                        Access = FileAccess.Write,
                        Share = FileShare.None,
                        UnixCreateMode = Private,
                    }
                )
            )
            {
                JsonSerializer.Serialize(output, new Content(kept), FileOptions);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Without a stored record a retry could duplicate the write, so refuse to start it.
            throw new ApiErrorException("idempotency_unavailable", 503);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
