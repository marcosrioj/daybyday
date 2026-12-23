using System.Text.Json;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Common.Persistence.Entities;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

// The idempotency keys of one user in memory. IdempotencyKeyTests covers the handlers on a database.
internal sealed class MemoryIdempotency(TimeProvider clock) : IMcpIdempotencyService
{
    private readonly Dictionary<string, McpIdempotencyEntry> items = [];

    // Everything that is kept, as text, for a test that checks what is and is not in it.
    public string Dump() => JsonSerializer.Serialize(items.Values);

    public Task<string?> Reserve(string key, string action, string hash, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (
            items.TryGetValue(key, out var earlier)
            && earlier.CreatedUtc > now - McpIdempotencyRules.Retention
        )
        {
            return Task.FromResult<string?>(McpIdempotencyRules.Replay(earlier, action, hash));
        }
        items[key] = new()
        {
            Key = key,
            Action = action,
            Hash = hash,
            CreatedUtc = now,
        };
        return Task.FromResult<string?>(null);
    }

    public Task<bool> Complete(string key, string reply, CancellationToken ct)
    {
        items[key].Result = reply;
        return Task.FromResult(true);
    }

    public Task<bool> Abandon(string key, CancellationToken ct) => Task.FromResult(items.Remove(key));
}
