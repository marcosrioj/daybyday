using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

// The users' private documents in memory, in place of security.user_documents. A test that needs the stored text
// reads it back with Read, as the production store would.
public sealed class MemoryDocuments : IUserDocuments
{
    private readonly Dictionary<(Guid, string), string> items = [];
    private readonly Lock gate = new();

    public string? Read(Guid userId, string name)
    {
        lock (gate)
        {
            return items.GetValueOrDefault((userId, name));
        }
    }

    public void Write(Guid userId, string name, string content)
    {
        lock (gate)
        {
            items[(userId, name)] = content;
        }
    }

    public bool Delete(Guid userId, string name)
    {
        lock (gate)
        {
            return items.Remove((userId, name));
        }
    }

    public (Guid UserId, string Content)[] All(string name)
    {
        lock (gate)
        {
            return items
                .Where(item => item.Key.Item2 == name)
                .Select(item => (item.Key.Item1, item.Value))
                .ToArray();
        }
    }

    public void DeleteAll(Guid userId)
    {
        lock (gate)
        {
            foreach (var key in items.Keys.Where(key => key.Item1 == userId).ToArray())
            {
                items.Remove(key);
            }
        }
    }

    public int Count
    {
        get
        {
            lock (gate)
            {
                return items.Count;
            }
        }
    }
}

// The MCP idempotency entries in memory, in place of security.mcp_idempotency. The rules are the database store's.
public sealed class MemoryIdempotencyRecords : IMcpIdempotencyRecords
{
    private readonly Dictionary<(Guid, string), McpIdempotencyStore.Entry> items = [];

    // Everything the store keeps, as text, for a test that checks what is and is not in it.
    public string Dump() => System.Text.Json.JsonSerializer.Serialize(items.Values);

    public int Count => items.Count;

    public McpIdempotencyStore.Entry? Reserve(
        Guid user,
        McpIdempotencyStore.Entry entry,
        DateTimeOffset notBefore,
        int keep
    )
    {
        foreach (var old in items.Where(item => item.Value.CreatedUtc <= notBefore).ToArray())
        {
            items.Remove(old.Key);
        }
        if (items.TryGetValue((user, entry.Key), out var existing))
        {
            return existing;
        }
        var own = items
            .Where(item => item.Key.Item1 == user)
            .OrderBy(item => item.Value.CreatedUtc)
            .ToArray();
        foreach (var old in own.Take(Math.Max(0, own.Length - keep + 1)))
        {
            items.Remove(old.Key);
        }
        items[(user, entry.Key)] = entry;
        return null;
    }

    public void Complete(Guid user, string key, string? result)
    {
        if (items.TryGetValue((user, key), out var entry))
        {
            items[(user, key)] = entry with { Result = result };
        }
    }

    public void Abandon(Guid user, string key)
    {
        if (items.TryGetValue((user, key), out var entry) && entry.Result == null)
        {
            items.Remove((user, key));
        }
    }
}
