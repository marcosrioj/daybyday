using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Api.Mcp;

public static class McpAccess
{
    public const string Path = "/api/mcp";
    private const int MaxBody = 64 * 1024;

    // A full question, answer, tags and detail can take six bytes per UTF-16 unit in escaped JSON.
    private const int MaxQuestionBody = 72 * 1024;

    // Email attachments travel as base64 or escaped text. Only the tools that accept files may use this bound.
    private const int MaxMailBody = MailLimits.MaxRequestBytes;

    private static readonly string[] MailUploads =
    [
        "mail_send",
        "mail_reply",
        "mail_forward",
        "mail_draft_create",
        "mail_draft_update",
    ];

    private sealed record Tool(string Scope, params string[] Arguments);

    private static readonly Dictionary<string, Tool> Tools = new(StringComparer.Ordinal)
    {
        ["question_tags"] = new(McpScopes.KnowledgeRead, "search", "offset", "limit"),
        ["questions_list"] = new(McpScopes.KnowledgeRead, "search", "tag", "unanswered", "offset", "limit"),
        ["question_get"] = new(McpScopes.KnowledgeRead, "id"),
        ["question_create"] = new(McpScopes.KnowledgeWrite, "entry"),
        ["question_update"] = new(McpScopes.KnowledgeWrite, "id", "entry"),
        ["question_delete"] = new(McpScopes.KnowledgeWrite, "id", "version"),
        ["tasks_list"] = new(McpScopes.PlanningRead, "listId", "offset", "limit"),
        ["task_occurrences"] = new(McpScopes.PlanningRead, "from", "to", "offset", "limit"),
        ["task_create"] = new(McpScopes.PlanningWrite, "task"),
        ["task_update"] = new(McpScopes.PlanningWrite, "id", "task"),
        ["task_completion"] = new(McpScopes.PlanningWrite, "id", "completion"),
        ["task_delete"] = new(McpScopes.PlanningWrite, "id", "listId", "etag"),
        ["events_list"] = new(McpScopes.PlanningRead, "from", "to", "zone", "offset", "limit"),
        ["event_create"] = new(McpScopes.PlanningWrite, "event"),
        ["event_update"] = new(McpScopes.PlanningWrite, "event"),
        ["event_completion"] = new(McpScopes.PlanningWrite, "id", "completion"),
        ["event_delete"] = new(McpScopes.PlanningWrite, "id", "etag"),
        ["mail_send"] = new(McpScopes.MailSend, "email"),
        ["mail_reply"] = new(McpScopes.MailSend, "reply"),
        ["mail_forward"] = new(McpScopes.MailSend, "forward"),
        ["mail_draft_send"] = new(McpScopes.MailSend, "draftId", "listId", "taskId", "eventId"),
        ["mail_search"] = new(
            McpScopes.MailRead,
            "query",
            "labelIds",
            "includeSpamTrash",
            "pageToken",
            "limit"
        ),
        ["mail_get"] = new(McpScopes.MailRead, "messageId"),
        ["mail_thread_get"] = new(McpScopes.MailRead, "threadId"),
        ["mail_attachment_get"] = new(McpScopes.MailRead, "messageId", "partId"),
        ["mail_labels_list"] = new(McpScopes.MailRead),
        ["mail_drafts_list"] = new(McpScopes.MailRead, "query", "pageToken", "limit"),
        ["mail_draft_get"] = new(McpScopes.MailRead, "draftId"),
        ["mail_draft_create"] = new(McpScopes.MailWrite, "draft"),
        ["mail_draft_update"] = new(McpScopes.MailWrite, "draftId", "draft"),
        ["mail_draft_delete"] = new(McpScopes.MailWrite, "draftId", "listId", "taskId", "eventId"),
        ["mail_label_create"] = new(McpScopes.MailWrite, "label"),
        ["mail_label_update"] = new(McpScopes.MailWrite, "labelId", "label"),
        ["mail_label_delete"] = new(McpScopes.MailWrite, "labelId"),
        ["mail_modify"] = new(McpScopes.MailWrite, "change"),
        ["mail_trash"] = new(McpScopes.MailWrite, "trash"),
        ["activity_list"] = new(
            McpScopes.ActivityRead,
            "offset",
            "limit",
            "status",
            "action",
            "source",
            "interactionId"
        ),
        ["activity_append"] = new(McpScopes.ActivityWrite, "interactionId"),
    };

    internal static bool Allows(string[] scopes, string? name) =>
        name != null && Tools.TryGetValue(name, out var tool) && scopes.Contains(tool.Scope);

    public static string[] CheckBearer(HttpRequest request)
    {
        var authorization = request.Headers.Authorization;
        if (
            authorization.Count != 1
            || authorization[0] is not { Length: 71 } value
            || !value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
        )
        {
            throw ApiErrorException.Denied;
        }

        return request.HttpContext.RequestServices.GetRequiredService<McpKeyStore>().Authenticate(value[7..]);
    }

    public static async Task Validate(HttpRequest request, CancellationToken ct)
    {
        var scopes = CheckBearer(request);
        // Authenticate before raising the bound. The tool named in the body must then fit its own bound.
        var limit =
            scopes.Contains(McpScopes.MailSend) || scopes.Contains(McpScopes.MailWrite) ? MaxMailBody
            : scopes.Contains(McpScopes.KnowledgeWrite) ? MaxQuestionBody
            : MaxBody;
        if (
            request.QueryString.HasValue
            || request.Method != "POST"
            || !request.HasJsonContentType()
            || request.Headers.ContainsKey("Content-Encoding")
            || request.ContentLength > limit
        )
        {
            throw new ApiErrorException("invalid_mcp", 400);
        }

        if (
            limit > MaxBody
            && request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>()
                is { IsReadOnly: false, MaxRequestBodySize: MaxBody } bodyLimit
        )
        {
            bodyLimit.MaxRequestBodySize = limit;
        }

        request.EnableBuffering(limit, limit);
        using var doc = await Read(request.Body, ct);
        var length = request.Body.Position;
        request.Body.Position = 0;
        var root = doc.RootElement;
        CheckText(root);
        if (root.ValueKind != JsonValueKind.Object || Text(root, "method") is not { Length: > 0 } method)
        {
            throw new ApiErrorException("invalid_mcp", 400);
        }
        var action = root.TryGetProperty("params", out var parameters) ? Text(parameters, "name") : null;
        var allowed =
            method != "tools/call"
                ? MaxBody
                : action switch
                {
                    "question_create" or "question_update" => MaxQuestionBody,
                    _ when MailUploads.Contains(action) => MaxMailBody,
                    _ => MaxBody,
                };
        if (length > limit || length > allowed)
        {
            throw new ApiErrorException("invalid_mcp", 400);
        }
        if (method == "resources/read")
        {
            throw new ApiErrorException("insufficient_scope", 403);
        }
        if (method != "tools/call")
        {
            return;
        }

        if (action == null)
        {
            throw new ApiErrorException("invalid_mcp", 400);
        }
        if (!Tools.TryGetValue(action, out var tool))
        {
            throw new ApiErrorException("insufficient_scope", 403);
        }

        var service = request.HttpContext.RequestServices.GetRequiredService<IActivityService>();
        if (!scopes.Contains(tool.Scope))
        {
            await Reject(service, action, "insufficient_scope", 403, ct);
        }

        var hasArguments = parameters.TryGetProperty("arguments", out var args);
        if (
            hasArguments
            && (
                args.ValueKind != JsonValueKind.Object
                || args.EnumerateObject()
                    .Any(arg =>
                        arg.Name != "detail"
                        && (!tool.Arguments.Contains(arg.Name) || arg.Value.ValueKind == JsonValueKind.Null)
                    )
            )
        )
        {
            await Reject(service, action, "invalid_arguments", 422, ct);
        }

        // The occurrence feed has its own read-only IDs. Only tasks_list returns writable task IDs.
        if (
            action is "task_completion" or "task_update" or "task_delete"
            && Text(args, "id")?.StartsWith("mcp/", StringComparison.Ordinal) == true
        )
        {
            await Reject(service, action, "invalid_arguments", 422, ct);
        }

        var detail = Text(args, "detail");
        // mail:send sends as the owner and mail:write changes the mailbox, so both need a reason.
        var required =
            tool.Scope.EndsWith(":write", StringComparison.Ordinal) || tool.Scope == McpScopes.MailSend;
        if (
            (required || hasArguments && args.TryGetProperty("detail", out _))
            && !ActivityDetail.Valid(detail)
        )
        {
            await Reject(service, action, "invalid_detail", 422, ct);
        }

        request.HttpContext.Items[typeof(McpInvocation)] = new McpInvocation(
            action,
            McpTarget.Describe(action, args),
            detail?.Trim() ?? ""
        );
    }

    internal static string? Text(JsonElement parent, string property) =>
        parent.ValueKind == JsonValueKind.Object
        && parent.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static async Task<JsonDocument> Read(Stream body, CancellationToken ct)
    {
        try
        {
            return await JsonDocument.ParseAsync(
                body,
                new JsonDocumentOptions { MaxDepth = 12, AllowDuplicateProperties = false },
                ct
            );
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or JsonException)
        {
            throw new ApiErrorException("invalid_mcp", 400);
        }
    }

    // JsonDocument defers Unicode decoding. Reject malformed text before logging or dispatching a tool.
    private static void CheckText(JsonElement value)
    {
        try
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var property in value.EnumerateObject())
                    {
                        _ = property.Name;
                        CheckText(property.Value);
                    }
                    break;
                case JsonValueKind.Array:
                    foreach (var item in value.EnumerateArray())
                    {
                        CheckText(item);
                    }
                    break;
                case JsonValueKind.String:
                    _ = value.GetString();
                    break;
            }
        }
        catch (InvalidOperationException)
        {
            throw new ApiErrorException("invalid_mcp", 400);
        }
    }

    private static async Task Reject(
        IActivityService service,
        string action,
        string reason,
        int code,
        CancellationToken ct
    )
    {
        var id = await service.Start(action, "", "", ct);
        await McpInvocation.Finish(service, id, "failed", "", reason);
        throw new ApiErrorException(reason, code);
    }
}
