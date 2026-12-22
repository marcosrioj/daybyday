using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Security.Business.Session.Activity;

// Remembers the result of each keyed create for 24 hours, so a retry returns the original result instead of
// creating a second record. Each user has their own keys. The records hold keys, request digests and results only.
public sealed class McpIdempotencyStore(IMcpIdempotencyRecords records, TimeProvider? clock = null)
{
    public const int MaxKeyLength = 128;
    public static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    private const int MaxEntries = 2000;
    private const int MaxResultLength = 1024 * 1024;

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly Lock gate = new();

    // Result is null while the first call is still running, or if it ended without a confirmed outcome.
    public sealed record Entry(
        string Key,
        string Action,
        string Hash,
        string? Result,
        DateTimeOffset CreatedUtc
    );

    // Replay is true when the key already completed with the same request. Result is the stored reply.
    public sealed record Decision(bool Replay, string? Result);

    // What the caller of a rejected key is told.
    public const string KeyRule = "Use 1 to 128 visible characters without spaces, such as a UUID.";

    public static bool ValidKey(string? key) =>
        key is { Length: >= 1 and <= MaxKeyLength } && key.All(c => c is > ' ' and < '\u007f');

    public Decision Begin(Guid user, string key, string action, string hash)
    {
        lock (gate)
        {
            var now = time.GetUtcNow();
            var existing = records.Reserve(
                user,
                new Entry(key, action, hash, null, now),
                now - Retention,
                MaxEntries
            );
            if (existing == null)
            {
                return new(false, null);
            }
            if (existing.Action != action || existing.Hash != hash)
            {
                throw new ApiErrorException("idempotency_key_reused", 409);
            }
            return existing.Result is { } result
                ? new(true, result)
                : throw new ApiErrorException("idempotency_key_pending", 409);
        }
    }

    public void Complete(Guid user, string key, string result)
    {
        lock (gate)
        {
            // A reply too large to store is dropped. A retry then asks the caller to check the record.
            records.Complete(user, key, result.Length <= MaxResultLength ? result : null);
        }
    }

    // Only for a call that certainly changed nothing, such as a rejected request. A retry may reuse the key.
    public void Abandon(Guid user, string key)
    {
        lock (gate)
        {
            records.Abandon(user, key);
        }
    }
}

// Where the entries live. The host keeps them in the database. Without a record a retry could duplicate a write, so a
// failure throws idempotency_unavailable (503) and the call is refused.
public interface IMcpIdempotencyRecords
{
    // Drops the entries older than notBefore and keeps only the newest keep for the user, then stores the entry unless
    // the user already has that key. Returns the entry that was there, or null when this one was stored.
    McpIdempotencyStore.Entry? Reserve(
        Guid user,
        McpIdempotencyStore.Entry entry,
        DateTimeOffset notBefore,
        int keep
    );

    void Complete(Guid user, string key, string? result);

    // Removes the entry only while it has no result.
    void Abandon(Guid user, string key);
}
