using System.Text.Json;
using DayByDay.Security.Business.Session.Activity;

namespace DayByDay.Api.Mcp;

internal static class McpTarget
{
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
            "mail_send" when Field("taskId", "email") != "" => Task(
                Field("listId", "email"),
                Field("taskId", "email")
            ),
            "mail_send" when Field("eventId", "email") != "" => $"primary event={Field("eventId", "email")}",
            "mail_send" => "mail",
            "mail_search" or "mail_labels_list" or "mail_drafts_list" => "mail",
            "mail_get" or "mail_attachment_get" => Mail("message", Field("messageId")),
            "mail_thread_get" => Mail("thread", Field("threadId")),
            "mail_draft_get" => Mail("draft", Field("draftId")),
            "mail_label_create" => "mail",
            "mail_label_update" or "mail_label_delete" => Mail("label", Field("labelId")),
            "mail_reply" => Linked("reply") ?? Mail("message", Field("messageId", "reply")),
            "mail_forward" => Linked("forward") ?? Mail("message", Field("messageId", "forward")),
            "mail_draft_create" => Linked("draft") ?? "mail",
            "mail_draft_update" => Linked("draft") ?? Mail("draft", Field("draftId")),
            "mail_draft_send" or "mail_draft_delete" => Linked(null) ?? Mail("draft", Field("draftId")),
            "mail_modify" => Linked("change") ?? Changed(),
            "mail_trash" => Linked("trash")
                ?? (
                    Field("threadId", "trash") != ""
                        ? Mail("thread", Field("threadId", "trash"))
                        : Mail("message", Field("messageId", "trash"))
                ),
            "sms_status" or "sms_threads" or "sms_search" => "sms",
            "sms_draft_create" when Field("itemKind", "draft") == "task" =>
                $"task={Field("itemId", "draft")}",
            "sms_draft_create" when Field("itemKind", "draft") == "event" =>
                $"primary event={Field("itemId", "draft")}",
            "sms_draft_create" => "sms",
            "sms_link" when Field("itemKind") == "task" => $"task={Field("itemId")}",
            "sms_link" when Field("itemKind") == "event" => $"primary event={Field("itemId")}",
            "sms_draft_update" or "sms_send" => Text("draft", Field("draftId")),
            "sms_get" or "sms_reply" or "sms_link" => Text("thread", Field("threadId")),
            _ => "",
        };

        // A mail action linked to a task or event belongs to that record's history.
        string? Linked(string? parent) =>
            Field("taskId", parent) != "" ? Task(Field("listId", parent), Field("taskId", parent))
            : Field("eventId", parent) != "" ? $"primary event={Field("eventId", parent)}"
            : null;

        // Matches the target the Mail feature logs: one message or conversation by ID, several as mail.
        string Changed()
        {
            if (Field("threadId", "change") != "")
            {
                return Mail("thread", Field("threadId", "change"));
            }
            return
                args.ValueKind == JsonValueKind.Object
                && args.TryGetProperty("change", out var change)
                && change.ValueKind == JsonValueKind.Object
                && change.TryGetProperty("messageIds", out var ids)
                && ids.ValueKind == JsonValueKind.Array
                && ids.GetArrayLength() == 1
                && ids[0].ValueKind == JsonValueKind.String
                ? Mail("message", Identifier(ids[0].GetString()))
                : "mail";
        }
    }

    // An update names its list only when it moves the task.
    private static string Task(string list, string id) =>
        list == "" ? $"task={id}" : $"list={list} task={id}";

    private static string Mail(string kind, string id) => id == "" ? "mail" : $"mail {kind}={id}";

    private static string Text(string kind, string id) => id == "" ? "sms" : $"sms {kind}={id}";

    internal static string Identifier(string? value) =>
        value is { Length: > 0 and <= 1200 }
        && ActivityDetail.Valid(value)
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '@' or ':' or '=' or '/')
            ? value
            : "";
}
