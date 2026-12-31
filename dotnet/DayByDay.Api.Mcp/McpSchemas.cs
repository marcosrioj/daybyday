using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Security.Business.Session.Activity;
using ModelContextProtocol.Protocol;

namespace DayByDay.Api.Mcp;

// Publishes the limits the services enforce, so a client sees them in tools/list instead of learning them from errors.
// The limits are the services' own constants, repeated here because the request records carry no annotations.
// A test compares the table with the published schemas.
internal static class McpSchemas
{
    private enum Kind
    {
        Text,
        Items,
        Number,
    }

    private sealed record Limit(string Tool, string Path, Kind Kind, int? Min, int? Max);

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
    };

    private static readonly ConcurrentDictionary<string, JsonElement> Inputs = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, JsonElement> Outputs = new(StringComparer.Ordinal);
    private static readonly Lazy<ILookup<string, Limit>> Table = new(Build);

    public static Tool Refine(Tool tool)
    {
        tool.InputSchema = Inputs.GetOrAdd(tool.Name, _ => Input(tool));
        if (tool.OutputSchema is { } output)
        {
            tool.OutputSchema = Outputs.GetOrAdd(tool.Name, _ => Output(tool.Name, output));
        }
        return tool;
    }

    private static JsonElement Input(Tool tool)
    {
        var schema = JsonNode.Parse(tool.InputSchema.GetRawText())!;
        // Every tool accepts a detail. Writes require it.
        Apply(schema, new(tool.Name, "detail", Kind.Text, 1, 2000));
        Apply(schema, new(tool.Name, "idempotencyKey", Kind.Text, 1, McpIdempotencyRules.MaxKeyLength));
        foreach (var limit in Table.Value[tool.Name])
        {
            Apply(schema, limit);
        }
        return JsonSerializer.SerializeToElement(schema);
    }

    // The task list holds full tasks or summaries, depending on the fields argument.
    private static JsonElement Output(string name, JsonElement schema)
    {
        if (name != "tasks_list")
        {
            return schema;
        }
        var node = JsonNode.Parse(schema.GetRawText())!;
        if (node["properties"]?["tasks"]?["items"] is JsonObject items)
        {
            items.Clear();
            items["anyOf"] = new JsonArray(
                JsonSchemaExporter.GetJsonSchemaAsNode(Web, typeof(TaskDto)),
                JsonSchemaExporter.GetJsonSchemaAsNode(Web, typeof(TaskSummaryDto))
            );
        }
        return JsonSerializer.SerializeToElement(node);
    }

    private static void Apply(JsonNode schema, Limit limit)
    {
        var node = schema;
        foreach (var part in limit.Path.Split('.'))
        {
            var array = part.EndsWith("[]", StringComparison.Ordinal);
            node = node?["properties"]?[array ? part[..^2] : part];
            if (array)
            {
                node = node?["items"];
            }
        }
        if (node is not JsonObject target)
        {
            return;
        }
        var (min, max) = limit.Kind switch
        {
            Kind.Text => ("minLength", "maxLength"),
            Kind.Items => ("minItems", "maxItems"),
            _ => ("minimum", "maximum"),
        };
        if (limit.Min is { } low)
        {
            target[min] = low;
        }
        if (limit.Max is { } high)
        {
            target[max] = high;
        }
    }

    private static ILookup<string, Limit> Build()
    {
        var rows = new List<Limit>();

        void Text(string tool, string path, int? min, int? max) =>
            rows.Add(new(tool, path, Kind.Text, min, max));
        void Items(string tool, string path, int? min, int? max) =>
            rows.Add(new(tool, path, Kind.Items, min, max));
        void Number(string tool, string path, int? min, int? max) =>
            rows.Add(new(tool, path, Kind.Number, min, max));

        void Page(string tool, int max)
        {
            Number(tool, "offset", 0, null);
            Number(tool, "limit", 1, max);
        }

        void Source(string tool, string prefix)
        {
            Text(tool, prefix + "provider", 1, 16);
            Text(tool, prefix + "externalId", 1, 256);
        }

        void Task(string tool, string prefix, bool create)
        {
            Text(tool, prefix + "title", 1, 1024);
            Text(tool, prefix + "description", null, 200_000);
            Text(tool, prefix + "listId", 1, 512);
            if (create)
            {
                Text(tool, prefix + "parentId", 1, 512);
                Source(tool, prefix);
            }
            else
            {
                Text(tool, prefix + "etag", 1, 512);
            }
        }

        void Entry(string tool, string prefix)
        {
            Text(tool, prefix + "question", 1, 500);
            Text(tool, prefix + "answer", null, 8000);
            Items(tool, prefix + "tags", null, 12);
            Text(tool, prefix + "tags[]", 1, 48);
        }

        void Event(string tool)
        {
            Text(tool, "event.title", 1, 1024);
            Text(tool, "event.description", null, 200_000);
            Text(tool, "event.location", null, 1024);
            Text(tool, "event.zone", 1, 100);
            Text(tool, "event.etag", 1, 512);
            Items(tool, "event.reminders", null, 5);
        }

        void Mail(string tool, string prefix, bool recipients)
        {
            Text(tool, prefix + "body", null, 16_000);
            if (recipients)
            {
                Items(tool, prefix + "to", 1, 50);
            }
            Items(tool, prefix + "cc", null, 50);
            Items(tool, prefix + "bcc", null, 50);
            Items(tool, prefix + "attachments", null, EmailLimits.MaxAttachments);
            Text(tool, prefix + "attachments[].fileName", 1, 200);
        }

        Page("tasks_list", 100);
        Text("tasks_list", "search", null, 100);
        Text("tasks_list", "listId", 1, 512);
        Text("task_get", "id", 1, 512);
        Page("task_occurrences", 100);
        Page("events_list", 100);
        Text("events_list", "search", null, 100);
        Text("events_list", "zone", 1, 100);
        Task("task_create", "task.", true);
        Task("task_update", "task.", false);
        Text("task_update", "id", 1, 512);
        Text("task_completion", "id", 1, 512);
        Text("task_completion", "completion.etag", 1, 512);
        Text("task_completion", "completion.listId", 1, 512);
        Text("task_delete", "id", 1, 512);
        Text("task_delete", "listId", 1, 512);
        Text("task_delete", "etag", 1, 512);
        Text("task_list_create", "title", 1, 200);
        Text("task_list_rename", "id", 1, 512);
        Text("task_list_rename", "title", 1, 200);
        Text("task_list_delete", "id", 1, 512);
        Text("task_list_delete", "moveToListId", 1, 512);
        foreach (var tool in new[] { "tasks_batch_create", "tasks_batch_update" })
        {
            Items(tool, "items", 1, 100);
            Task(tool, "items[].task.", tool.EndsWith("create", StringComparison.Ordinal));
        }
        Text("tasks_batch_update", "items[].id", 1, 512);
        foreach (var tool in new[] { "tasks_batch_delete", "events_batch_delete" })
        {
            Items(tool, "items", 1, 100);
            Text(tool, "items[].id", 1, 512);
            Text(tool, "items[].listId", 1, 512);
            Text(tool, "items[].etag", 1, 512);
        }
        Event("event_create");
        Event("event_update");
        Text("event_create", "event.id", 32, 32);
        Source("event_create", "event.");
        Text("event_update", "event.id", 1, 512);
        Text("event_completion", "id", 1, 512);
        Text("event_completion", "completion.etag", 1, 512);
        Text("event_delete", "id", 1, 512);
        Text("event_delete", "etag", 1, 512);

        Page("question_tags", 100);
        Text("question_tags", "search", null, 48);
        Page("questions_list", 100);
        Text("questions_list", "search", null, 100);
        Text("questions_list", "tag", null, 48);
        Entry("question_create", "entry.");
        Entry("question_update", "entry.");
        foreach (var tool in new[] { "questions_batch_create", "questions_batch_update" })
        {
            Items(tool, "items", 1, 100);
            Entry(tool, "items[].entry.");
        }

        Text("today_context", "zone", 1, 64);
        Text("search_all", "query", 1, 100);
        Text("search_all", "zone", 1, 64);
        Items("search_all", "types", 1, 4);
        Number("search_all", "limit", 1, 25);
        Text("changes_since", "cursor", 1, 64);

        Text("task_items_list", "taskId", 1, 512);
        Text("task_item_create", "taskId", 1, 512);
        Text("task_item_create", "item.text", 1, 2000);
        Text("task_item_create", "item.key", null, 200);
        Text("task_item_update", "item.text", 1, 2000);
        Text("task_items_batch_upsert", "taskId", 1, 512);
        Items("task_items_batch_upsert", "items", 1, 100);
        Text("task_items_batch_upsert", "items[].key", 1, 200);
        Text("task_items_batch_upsert", "items[].text", 1, 2000);
        Page("record_history", 100);
        Text("attachment_add", "file.fileName", 1, 255);
        Text("attachment_add", "kind", 1, 16);

        Page("activity_list", 100);

        Items("messages_reprocess", "messageIds", 1, MessageLimits.MaxReplay);
        Items("messages_reprocess", "remoteIds", 1, MessageLimits.MaxReplay);
        Text("messages_reprocess", "remoteIds[]", 1, 200);
        Text("messages_reprocess", "pageToken", 1, 512);
        Number("messages_reprocess", "limit", 1, MessageLimits.MaxReplay);
        Page("messages_threads", MessageLimits.MaxPage);
        Text("messages_threads", "itemId", 1, 256);
        Text("messages_search", "query", null, 500);
        Items("messages_search", "labelIds", null, 20);
        Page("messages_search", EmailLimits.MaxPage);
        Page("messages_drafts_list", EmailLimits.MaxPage);
        Text("messages_drafts_list", "query", null, 500);
        Text("messages_send", "approval", 32, 32);
        Mail("messages_send", "email.", true);
        Text("messages_send", "email.subject", 1, 250);
        Mail("messages_draft_create", "email.", false);
        Text("messages_draft_create", "email.subject", null, 250);
        Mail("messages_draft_update", "email.", false);
        Text("messages_draft_update", "email.subject", null, 250);
        Text("messages_draft_create", "sms.text", null, SmsLimits.MaxText);
        Text("messages_draft_create", "sms.number", 1, SmsLimits.MaxNumber);
        Text("messages_draft_create", "sms.name", null, MessageLimits.MaxName);
        Text("messages_draft_update", "sms.text", null, SmsLimits.MaxText);
        // An answer by text message has room for less, which only its handler can know.
        Text("messages_reply", "reply.text", null, 16_000);
        Text("messages_reply", "reply.approval", 32, 32);
        Items("messages_reply", "reply.email.cc", null, 50);
        Items("messages_reply", "reply.email.bcc", null, 50);
        Items("messages_reply", "reply.email.attachments", null, EmailLimits.MaxAttachments);
        Text("messages_reply", "reply.email.attachments[].fileName", 1, 200);
        Mail("messages_forward", "forward.", true);
        Text("messages_forward", "forward.approval", 32, 32);
        Text("messages_link", "itemKind", 1, 8);
        Text("messages_link", "itemId", 1, 256);
        Items("messages_modify", "change.remoteIds", 1, 100);
        Text("messages_label_create", "label.name", 1, 225);
        Text("messages_label_update", "label.name", 1, 225);

        return rows.ToLookup(row => row.Tool, StringComparer.Ordinal);
    }
}
