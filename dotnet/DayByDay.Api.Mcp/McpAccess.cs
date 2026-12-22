using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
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

    // A batch carries up to 100 tasks or questions. 100 entries of 8,000 characters need about 1 MiB before escaping.
    private const int MaxBatchBody = 2 * 1024 * 1024;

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

    private sealed record Tool(string Scope, params string[] Arguments)
    {
        // A tool that reads across areas needs any one of these scopes. It then returns only what the key may read.
        public string[]? Any { get; init; }

        public bool Permits(string[] scopes) => Any?.Any(scopes.Contains) ?? scopes.Contains(Scope);
    }

    internal static readonly string[] OverviewScopes =
    [
        McpScopes.PlanningRead,
        McpScopes.KnowledgeRead,
        McpScopes.MailRead,
    ];

    private static readonly Dictionary<string, Tool> Tools = new(StringComparer.Ordinal)
    {
        ["question_tags"] = new(McpScopes.KnowledgeRead, "search", "offset", "limit"),
        ["questions_list"] = new(McpScopes.KnowledgeRead, "search", "tag", "unanswered", "offset", "limit"),
        ["question_get"] = new(McpScopes.KnowledgeRead, "id"),
        ["question_create"] = new(McpScopes.KnowledgeWrite, "entry", "idempotencyKey"),
        ["question_update"] = new(McpScopes.KnowledgeWrite, "id", "entry"),
        ["questions_batch_create"] = new(McpScopes.KnowledgeWrite, "items", "idempotencyKey"),
        ["questions_batch_update"] = new(McpScopes.KnowledgeWrite, "items"),
        ["question_delete"] = new(McpScopes.KnowledgeWrite, "id", "version"),
        ["tasks_list"] = new(
            McpScopes.PlanningRead,
            "listId",
            "status",
            "dueFrom",
            "dueTo",
            "deadlineFrom",
            "deadlineTo",
            "search",
            "fields",
            "offset",
            "limit"
        ),
        ["task_get"] = new(McpScopes.PlanningRead, "id"),
        ["task_occurrences"] = new(McpScopes.PlanningRead, "from", "to", "offset", "limit"),
        ["task_create"] = new(McpScopes.PlanningWrite, "task", "idempotencyKey"),
        ["tasks_batch_create"] = new(McpScopes.PlanningWrite, "items", "idempotencyKey"),
        ["tasks_batch_update"] = new(McpScopes.PlanningWrite, "items"),
        ["task_update"] = new(McpScopes.PlanningWrite, "id", "task"),
        ["task_completion"] = new(McpScopes.PlanningWrite, "id", "completion"),
        ["task_delete"] = new(McpScopes.PlanningWrite, "id", "listId", "etag"),
        ["task_list_create"] = new(McpScopes.PlanningWrite, "title"),
        ["task_list_rename"] = new(McpScopes.PlanningWrite, "id", "title"),
        ["task_list_delete"] = new(McpScopes.PlanningWrite, "id", "moveToListId", "deleteTasks"),
        ["events_list"] = new(McpScopes.PlanningRead, "from", "to", "zone", "search", "offset", "limit"),
        ["event_create"] = new(McpScopes.PlanningWrite, "event", "idempotencyKey"),
        ["event_update"] = new(McpScopes.PlanningWrite, "event"),
        ["event_completion"] = new(McpScopes.PlanningWrite, "id", "completion"),
        ["event_delete"] = new(McpScopes.PlanningWrite, "id", "etag"),
        ["task_items_list"] = new(McpScopes.PlanningRead, "taskId"),
        ["task_item_create"] = new(McpScopes.PlanningWrite, "taskId", "item", "etag", "idempotencyKey"),
        ["task_item_update"] = new(McpScopes.PlanningWrite, "taskId", "itemId", "item"),
        ["task_item_delete"] = new(McpScopes.PlanningWrite, "taskId", "itemId"),
        ["task_items_batch_upsert"] = new(
            McpScopes.PlanningWrite,
            "taskId",
            "items",
            "etag",
            "idempotencyKey"
        ),
        ["record_history"] = new(McpScopes.PlanningRead, "kind", "recordId", "offset", "limit"),
        ["undo_last"] = new(McpScopes.PlanningWrite, "kind", "recordId", "operation"),
        ["attachments_list"] = new(McpScopes.PlanningRead, "kind", "ownerId"),
        ["attachment_get"] = new(McpScopes.PlanningRead, "id"),
        ["attachment_add"] = new(McpScopes.PlanningWrite, "kind", "ownerId", "file", "idempotencyKey"),
        ["attachment_delete"] = new(McpScopes.PlanningWrite, "id"),
        ["sync_status"] = new(McpScopes.PlanningRead),
        ["sync_conflicts"] = new(McpScopes.PlanningRead),
        ["sync_run"] = new(McpScopes.PlanningWrite),
        ["sync_resolve"] = new(McpScopes.PlanningWrite, "kind", "id", "keep"),
        ["mail_send"] = new(McpScopes.MailSend, "email", "idempotencyKey"),
        ["mail_reply"] = new(McpScopes.MailSend, "reply", "idempotencyKey"),
        ["mail_forward"] = new(McpScopes.MailSend, "forward", "idempotencyKey"),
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
        ["today_context"] = new(McpScopes.PlanningRead, "zone", "date") { Any = OverviewScopes },
        ["search_all"] = new(McpScopes.PlanningRead, "query", "types", "limit", "zone", "from")
        {
            Any = OverviewScopes,
        },
        ["changes_since"] = new(McpScopes.PlanningRead, "cursor")
        {
            Any = [.. OverviewScopes, McpScopes.ActivityRead],
        },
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
        name != null && Tools.TryGetValue(name, out var tool) && tool.Permits(scopes);

    private static string Token(HttpRequest request)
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
        return value[7..];
    }

    // The static key only. Local scripts use it, and DAY_MCP_STATIC_KEY=0 turns it off.
    public static string[] CheckBearer(HttpRequest request) =>
        request.HttpContext.RequestServices.GetRequiredService<McpKeyStore>().Authenticate(Token(request));

    // The user whose address the request used, or null for the owner's legacy address (the bare hostname and the
    // local /api/mcp path). The connector routing sets it from the request line and nothing else can.
    public static Guid? AddressUser(HttpContext context) =>
        context.Items.TryGetValue(McpAddress.ItemKey, out var value) && value is Guid user ? user : null;

    // Who is calling: the static key or an OAuth access token. Both reach the same scope check. Either must belong to
    // the user the address names. The static key is the owner's, so it works only at the owner's addresses.
    public static async Task<McpPrincipal> Authenticate(HttpRequest request, CancellationToken ct)
    {
        var token = Token(request);
        var services = request.HttpContext.RequestServices;
        var address = AddressUser(request.HttpContext);
        if (
            UserRoles.IsOwner(address ?? OwnerUser.OwnerId)
            && services.GetRequiredService<McpKeyStore>().TryAuthenticate(token) is { } scopes
        )
        {
            return new McpPrincipal(OwnerUser.OwnerId, "static_key", null, scopes);
        }
        if (
            services.GetService<IOAuthService>() is { } server
            && await server.Authenticate(token, address, ct) is { } oauth
        )
        {
            return new McpPrincipal(oauth.UserId, "oauth", oauth.ClientId, oauth.Scopes);
        }
        throw ApiErrorException.Denied;
    }

    public static System.Security.Claims.ClaimsPrincipal Acting(string type, Guid userId) =>
        new(
            new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(RequestUser.Claim, userId.ToString("D"))],
                type
            )
        );

    public static async Task Validate(HttpRequest request, CancellationToken ct)
    {
        var principal = await Authenticate(request, ct);
        // Everything after this point, including the activity a rejection records, acts for the connection's user.
        request.HttpContext.User = Acting("Mcp", principal.UserId);
        var scopes = principal.Scopes;
        // Authenticate before raising the bound. The tool named in the body must then fit its own bound.
        var limit =
            scopes.Contains(McpScopes.MailSend) || scopes.Contains(McpScopes.MailWrite) ? MaxMailBody
            : scopes.Contains(McpScopes.KnowledgeWrite) || scopes.Contains(McpScopes.PlanningWrite)
                ? MaxBatchBody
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
                    // A task or event description holds up to 200,000 characters, and a file travels as base64.
                    "task_create"
                    or "task_update"
                    or "event_create"
                    or "event_update"
                    or "task_items_batch_upsert"
                    or "attachment_add" => scopes.Contains(McpScopes.PlanningWrite) ? MaxBatchBody : MaxBody,
                    "tasks_batch_create"
                    or "tasks_batch_update"
                    or "questions_batch_create"
                    or "questions_batch_update" => MaxBatchBody,
                    _ when MailUploads.Contains(action) => scopes.Contains(McpScopes.MailSend)
                    || scopes.Contains(McpScopes.MailWrite)
                        ? MaxMailBody
                        : MaxBody,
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
        if (!tool.Permits(scopes))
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

        string? key = null;
        if (hasArguments && args.TryGetProperty("idempotencyKey", out var keyValue))
        {
            key = keyValue.ValueKind == JsonValueKind.String ? keyValue.GetString() : null;
            if (!McpIdempotencyStore.ValidKey(key))
            {
                await Reject(service, action, "invalid_idempotency_key", 422, ct);
            }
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
        )
        {
            Key = key,
            Hash = key == null ? null : Digest(args),
            Scopes = scopes,
            Principal = principal,
        };
    }

    // The same request in any property order gives the same digest. Detail and the key itself are not part of it.
    internal static string Digest(JsonElement args)
    {
        using var hash = SHA256.Create();
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            Canonical(writer, args, root: true);
        }
        return Convert.ToHexStringLower(hash.ComputeHash(buffer.ToArray()));
    }

    private static void Canonical(Utf8JsonWriter writer, JsonElement value, bool root = false)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (
                    var property in value
                        .EnumerateObject()
                        .Where(property => !root || property.Name is not ("detail" or "idempotencyKey"))
                        .OrderBy(property => property.Name, StringComparer.Ordinal)
                )
                {
                    writer.WritePropertyName(property.Name);
                    Canonical(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                {
                    Canonical(writer, item);
                }
                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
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
