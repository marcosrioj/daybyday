using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity;

// What an idempotency key looks like, how long it counts and what a repeated one means.
public static class McpIdempotencyRules
{
    public const int MaxKeyLength = 128;
    public const int MaxEntries = 2000;
    public const int MaxResultLength = 1024 * 1024;
    public static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    // What the caller of a rejected key is told.
    public const string KeyRule = "Use 1 to 128 visible characters without spaces, such as a UUID.";

    public static bool ValidKey(string? key) =>
        key is { Length: >= 1 and <= MaxKeyLength } && key.All(c => c is > ' ' and < '\u007f');

    // An assistant can put words of a question in its key, so the database keeps a digest of the key.
    public static string Stored(string key) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    // The reply of the earlier call with this key. A key stands for one request, so another request cannot use it. A
    // call without a reply is still running or ended without a confirmed outcome, so it is never repeated.
    public static string Replay(McpIdempotencyEntry earlier, string action, string hash)
    {
        if (earlier.Action != action || earlier.Hash != hash)
        {
            throw new ApiErrorException("idempotency_key_reused", 409);
        }
        return earlier.Result ?? throw new ApiErrorException("idempotency_key_pending", 409);
    }

    // Without its record a retry could write twice, so a call is refused when the database cannot keep one.
    public static ApiErrorException Unavailable => new("idempotency_unavailable", 503);

    public static bool StorageFailed(Exception error) =>
        error is DbUpdateException or InvalidOperationException or DbException;
}
