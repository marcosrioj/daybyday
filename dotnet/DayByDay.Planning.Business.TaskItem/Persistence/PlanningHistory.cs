using System.Text.Json;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Appends one history step per saved change. A step keeps the state before and after, which is what an undo needs.
internal static class PlanningHistory
{
    public const string Task = "task";
    public const string Event = "event";

    public static void Add(
        PlanningDbContext db,
        Guid userId,
        string kind,
        Guid recordId,
        int version,
        string operation,
        Guid operationId,
        string source,
        string? before,
        string after,
        DateTimeOffset now,
        string? agent = null
    ) =>
        db.RecordVersions.Add(
            new()
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Kind = kind,
                RecordId = recordId,
                RecordVersion = version,
                Operation = operation,
                OperationId = operationId,
                Source = source,
                Agent = agent,
                BeforeJson = before,
                AfterJson = after,
                CreatedUtc = now,
            }
        );

    private static readonly string[] Volatile =
    [
        "version",
        "updatedUtc",
        "syncState",
        "provider",
        "externalId",
        "externalEtag",
        "pushTruncated",
        "lastSyncedUtc",
        "checkedUtc",
        "source",
    ];

    // Whose record it is and the link to its copy at a provider. They say where the record is now, which an undo does not
    // change. Putting an older link back would push to a copy that has moved on, or create a second one.
    private static readonly string[] Kept =
    [
        nameof(TaskEntry.UserId),
        nameof(TaskEntry.Provider),
        nameof(TaskEntry.ExternalId),
        nameof(TaskEntry.ExternalEtag),
        nameof(TaskEntry.SyncState),
        nameof(TaskEntry.LastSyncedUtc),
        nameof(TaskEntry.PushTruncated),
    ];

    // Puts the content of a snapshot back into a record and keeps the record's current user and link. The values are put
    // together first, so only what differs is written. The database refuses any write to the user of a record, even of the
    // same value.
    public static void Restore<T>(EntityEntry<T> entry, T snapshot)
        where T : class
    {
        var values = entry.CurrentValues.Clone();
        values.SetValues(snapshot);
        foreach (var name in Kept)
        {
            values[name] = entry.CurrentValues[name];
        }
        entry.CurrentValues.SetValues(values);
    }

    // True when two snapshots hold the same content. Counters and sync bookkeeping are not content, so a record put back
    // to the state an operation left it in can still be undone from that operation.
    public static bool SameContent(string? current, string? after)
    {
        if (current == null || after == null)
        {
            return false;
        }
        return Normalize(System.Text.Json.Nodes.JsonNode.Parse(current))
            == Normalize(System.Text.Json.Nodes.JsonNode.Parse(after));
    }

    // PostgreSQL stores the snapshot as jsonb, which reorders keys, so compare a canonical form with sorted keys.
    private static string Normalize(System.Text.Json.Nodes.JsonNode? node)
    {
        Strip(node);
        return Canonical(node);
    }

    private static string Canonical(System.Text.Json.Nodes.JsonNode? node) =>
        node switch
        {
            System.Text.Json.Nodes.JsonObject obj => "{"
                + string.Join(
                    ",",
                    obj.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                        .Select(pair =>
                            System.Text.Json.JsonSerializer.Serialize(pair.Key) + ":" + Canonical(pair.Value)
                        )
                )
                + "}",
            System.Text.Json.Nodes.JsonArray array => "[" + string.Join(",", array.Select(Canonical)) + "]",
            null => "null",
            _ => node.ToJsonString(),
        };

    private static void Strip(System.Text.Json.Nodes.JsonNode? node)
    {
        switch (node)
        {
            case System.Text.Json.Nodes.JsonObject obj:
                foreach (var name in Volatile)
                {
                    obj.Remove(name);
                }
                foreach (var child in obj.Select(pair => pair.Value).ToArray())
                {
                    Strip(child);
                }
                break;
            case System.Text.Json.Nodes.JsonArray array:
                foreach (var child in array)
                {
                    Strip(child);
                }
                break;
        }
    }

    // The names of the top-level properties that differ between two snapshots.
    public static string[] ChangedFields(string? before, string after)
    {
        if (before == null)
        {
            return [];
        }
        using var older = JsonDocument.Parse(before);
        using var newer = JsonDocument.Parse(after);
        var names = new List<string>();
        foreach (var (name, value) in Properties(newer.RootElement))
        {
            if (!Properties(older.RootElement).TryGetValue(name, out var previous) || previous != value)
            {
                names.Add(name);
            }
        }
        names.Sort(StringComparer.Ordinal);
        return names.ToArray();
    }

    private static Dictionary<string, string> Properties(JsonElement element)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (element.ValueKind != JsonValueKind.Object)
        {
            return result;
        }
        foreach (var property in element.EnumerateObject())
        {
            if (property.Name is "version" or "updatedUtc")
            {
                continue;
            }
            result[property.Name] = property.Value.GetRawText();
        }
        return result;
    }
}
