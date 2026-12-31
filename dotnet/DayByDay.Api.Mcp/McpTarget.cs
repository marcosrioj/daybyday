using System.Text.Json;
using DayByDay.Security.Business.Session.Activity;

namespace DayByDay.Api.Mcp;

internal static class McpTarget
{
    // What belongs to no record of the planner, as the handlers of messages log it.
    private const string Messages = "messages";

    // Persist only bounded identifiers and range selectors, never task text, request bodies or etags. A call that changes a
    // record ends with the target that the change itself names, so this is what a read or a failed call keeps.
    internal static string Describe(string action, JsonElement args)
    {
        string Field(string name, string? parent = null)
        {
            var source = args;
            if (
                parent != null
                && (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(parent, out source))
            )
            {
                return "";
            }
            return Identifier(McpAccess.Text(source, name));
        }

        return action switch
        {
            "question_get"
            or "question_update"
            or "question_delete" when Guid.TryParseExact(Field("id"), "D", out var id) => $"question={id:D}",
            "task_create" => $"list={Field("listId", "task")}",
            "task_update" => Task(Field("listId", "task"), Field("id")),
            "task_completion" => Task(Field("listId", "completion"), Field("id")),
            "task_delete" => Task(Field("listId"), Field("id")),
            "task_list_create" => "task list",
            "task_list_rename" or "task_list_delete" => $"list={Field("id")}",
            "tasks_batch_create" or "tasks_batch_update" or "tasks_batch_delete" => "tasks batch",
            "events_batch_delete" => "events batch",
            "questions_batch_create" or "questions_batch_update" => "questions batch",
            "today_context" => $"zone={Field("zone")}",
            "search_all" => "overview search",
            "changes_since" => "overview changes",
            "task_get" => $"task={Field("id")}",
            "task_items_list"
            or "task_item_create"
            or "task_item_update"
            or "task_item_delete"
            or "task_items_batch_upsert" => $"task={Field("taskId")}",
            "record_history" => Field("kind") == "" ? "history" : $"{Field("kind")}={Field("recordId")}",
            "undo_last" => Field("kind") == "" ? "undo" : $"{Field("kind")}={Field("recordId")}",
            "attachments_list" or "attachment_add" => $"{Field("kind")}={Field("ownerId")}",
            "attachment_get" or "attachment_delete" => $"attachment={Field("id")}",
            "task_occurrences" => $"from={Field("from")} to={Field("to")}",
            "tasks_list" when Field("listId") != "" => $"list={Field("listId")}",
            "tasks_list" => "task lists",
            "events_list" => $"primary from={Field("from")} to={Field("to")} zone={Field("zone")}",
            "event_update" or "event_create" => $"primary event={Field("id", "event")}",
            "event_completion" or "event_delete" => $"primary event={Field("id")}",
            "activity_append" or "activity_list" => Field("interactionId"),
            "messages_reprocess" => $"messages account={Field("accountId")}",
            "messages_send" => Record("email") ?? Named("draft", "draftId", "remoteDraftId"),
            "messages_draft_create" => Record("email") ?? Record("sms") ?? Messages,
            "messages_draft_get" or "messages_draft_update" or "messages_draft_delete" => Named(
                "draft",
                "draftId",
                "remoteDraftId"
            ),
            "messages_reply" when Field("threadId") != "" => Named("thread", "threadId", "threadId"),
            "messages_get" or "messages_reply" or "messages_forward" => Named(
                "message",
                "messageId",
                "remoteId"
            ),
            "messages_attachment_get" => Named("message", "remoteId", "remoteId"),
            "messages_thread_get" => Named("thread", "threadId", "remoteThreadId"),
            "messages_link" => Record(null) ?? Named("thread", "threadId", "threadId"),
            "messages_label_update" or "messages_label_delete" => Named("label", "labelId", "labelId"),
            "messages_modify" => Changed(),
            "messages_trash" => Named("thread", "remoteThreadId", "remoteThreadId", "trash") is var thread
            && thread != Messages
                ? thread
                : Named("message", "remoteId", "remoteId", "trash"),
            _ when action.StartsWith("messages_", StringComparison.Ordinal) => Messages,
            _ => "",
        };

        // A message about a task or event belongs to the history of that record.
        string? Record(string? parent) =>
            (Field("itemKind", parent), Field("itemId", parent)) switch
            {
                (_, "") => null,
                ("task", var id) => $"task={id}",
                ("event", var id) => $"primary event={id}",
                _ => null,
            };

        // The ID of DayByDay comes first, and the one of the mailbox stands in for mail that is not saved here.
        string Named(string kind, string field, string remote, string? parent = null)
        {
            var id = Field(field, parent) is { Length: > 0 } own ? own : Field(remote, parent);
            return id == "" ? Messages : $"{Messages} {kind}={id}";
        }

        // Matches the target that the change itself logs: one message or conversation by its ID, several without one.
        string Changed()
        {
            if (Field("remoteThreadId", "change") != "")
            {
                return Named("thread", "remoteThreadId", "remoteThreadId", "change");
            }
            return
                args.ValueKind == JsonValueKind.Object
                && args.TryGetProperty("change", out var change)
                && change.ValueKind == JsonValueKind.Object
                && change.TryGetProperty("remoteIds", out var ids)
                && ids.ValueKind == JsonValueKind.Array
                && ids.GetArrayLength() == 1
                && ids[0].ValueKind == JsonValueKind.String
                && Identifier(ids[0].GetString()) is { Length: > 0 } id
                ? $"{Messages} message={id}"
                : Messages;
        }
    }

    // An update names its list only when it moves the task.
    private static string Task(string list, string id) =>
        list == "" ? $"task={id}" : $"list={list} task={id}";

    internal static string Identifier(string? value) =>
        value is { Length: > 0 and <= 1200 }
        && ActivityDetail.Valid(value)
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '@' or ':' or '=' or '/')
            ? value
            : "";
}
