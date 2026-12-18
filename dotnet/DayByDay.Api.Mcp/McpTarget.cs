using System.Text.Json;
using DayByDay.Security.Business.Session.Activity;

namespace DayByDay.Api.Mcp;

internal static class McpTarget
{
    // Persist only bounded identifiers and range selectors, never task text, request bodies or etags.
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
            "task_update" => $"list={Field("listId", "task")} task={Field("id")}",
            "task_completion" => $"list={Field("listId", "completion")} task={Field("id")}",
            "task_delete" => $"list={Field("listId")} task={Field("id")}",
            "task_occurrences" => $"from={Field("from")} to={Field("to")}",
            "tasks_list" when Field("listId") != "" => $"list={Field("listId")}",
            "tasks_list" => "Google task lists",
            "events_list" => $"primary from={Field("from")} to={Field("to")} zone={Field("zone")}",
            "event_update" or "event_create" => $"primary event={Field("id", "event")}",
            "event_completion" or "event_delete" => $"primary event={Field("id")}",
            "activity_append" or "activity_list" => Field("interactionId"),
            "routine_create" or "routine_update" => $"routine={Field("id", "routine")}",
            "run_request" => $"routine={Field("routineId")} run={Field("id")}",
            "routine_preview" => $"zone={Field("zone")}",
            _ => "",
        };
    }

    internal static string Identifier(string? value) =>
        value is { Length: > 0 and <= 1200 }
        && ActivityDetail.Valid(value)
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '@' or ':' or '=' or '/')
            ? value
            : "";
}
