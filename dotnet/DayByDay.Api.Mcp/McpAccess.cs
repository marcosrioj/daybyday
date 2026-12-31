using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Planning.Constants;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

public static class McpAccess
{
    public const string Path = "/api/mcp";
    private const string OpeningKey = "dayByDay.mcp.opening";
    private const int MaxBody = 64 * 1024;

    // A full question, answer, tags and detail can take six bytes per UTF-16 unit in escaped JSON.
    private const int MaxQuestionBody = 72 * 1024;

    // A batch carries up to 100 tasks or questions. 100 entries of 8,000 characters need about 1 MiB before escaping.
    private const int MaxBatchBody = PlanningLimits.MaxRecordRequestBytes;

    // Email attachments travel as base64 or escaped text. Only the tools that accept files may use this bound.
    private const int MaxMailBody = EmailLimits.MaxRequestBytes;

    private static readonly string[] MailUploads =
    [
        "messages_send",
        "messages_reply",
        "messages_forward",
        "messages_draft_create",
        "messages_draft_update",
    ];

    private sealed record Tool(string Scope)
    {
        // A tool that reads across areas needs any one of these scopes. It then returns only what the assistant may read.
        public string[]? Any { get; init; }

        public bool Permits(string[] scopes) => Any?.Any(scopes.Contains) ?? scopes.Contains(Scope);
    }

    internal static readonly string[] OverviewScopes =
    [
        McpScopes.PlanningRead,
        McpScopes.MemoryRead,
        McpScopes.EmailRead,
    ];

    // The permissions for messages, each on both channels.
    private static readonly string[] ReadMessages = [McpScopes.EmailRead, McpScopes.SmsRead];
    private static readonly string[] WriteMessages = [McpScopes.EmailWrite, McpScopes.SmsWrite];
    private static readonly string[] SendMessages = [McpScopes.EmailSend, McpScopes.SmsSend];

    private static readonly Dictionary<string, Tool> Tools = new(StringComparer.Ordinal)
    {
        ["question_tags"] = new(McpScopes.MemoryRead),
        ["questions_list"] = new(McpScopes.MemoryRead),
        ["question_get"] = new(McpScopes.MemoryRead),
        ["question_create"] = new(McpScopes.MemoryWrite),
        ["question_update"] = new(McpScopes.MemoryWrite),
        ["questions_batch_create"] = new(McpScopes.MemoryWrite),
        ["questions_batch_update"] = new(McpScopes.MemoryWrite),
        ["question_delete"] = new(McpScopes.MemoryWrite),
        ["tasks_list"] = new(McpScopes.PlanningRead),
        ["task_get"] = new(McpScopes.PlanningRead),
        ["task_occurrences"] = new(McpScopes.PlanningRead),
        ["task_create"] = new(McpScopes.PlanningWrite),
        ["tasks_batch_create"] = new(McpScopes.PlanningWrite),
        ["tasks_batch_update"] = new(McpScopes.PlanningWrite),
        ["tasks_batch_delete"] = new(McpScopes.PlanningWrite),
        ["task_update"] = new(McpScopes.PlanningWrite),
        ["task_completion"] = new(McpScopes.PlanningWrite),
        ["task_delete"] = new(McpScopes.PlanningWrite),
        ["task_list_create"] = new(McpScopes.PlanningWrite),
        ["task_list_rename"] = new(McpScopes.PlanningWrite),
        ["task_list_delete"] = new(McpScopes.PlanningWrite),
        ["events_list"] = new(McpScopes.PlanningRead),
        ["event_create"] = new(McpScopes.PlanningWrite),
        ["event_update"] = new(McpScopes.PlanningWrite),
        ["event_completion"] = new(McpScopes.PlanningWrite),
        ["event_delete"] = new(McpScopes.PlanningWrite),
        ["events_batch_delete"] = new(McpScopes.PlanningWrite),
        ["task_items_list"] = new(McpScopes.PlanningRead),
        ["task_item_create"] = new(McpScopes.PlanningWrite),
        ["task_item_update"] = new(McpScopes.PlanningWrite),
        ["task_item_delete"] = new(McpScopes.PlanningWrite),
        ["task_items_batch_upsert"] = new(McpScopes.PlanningWrite),
        ["record_history"] = new(McpScopes.PlanningRead),
        ["undo_last"] = new(McpScopes.PlanningWrite),
        ["attachments_list"] = new(McpScopes.PlanningRead),
        ["attachment_get"] = new(McpScopes.PlanningRead),
        ["attachment_add"] = new(McpScopes.PlanningWrite),
        ["attachment_delete"] = new(McpScopes.PlanningWrite),
        // A tool for both channels opens with the permission for either of them, and the handler asks for the one of the message
        // that the call names. Sending is a permission of its own, and so is what the mailbox throws away. Reading or
        // organizing never includes it.
        ["messages_status"] = new(McpScopes.EmailRead)
        {
            Any = [.. ReadMessages, .. WriteMessages, .. SendMessages],
        },
        ["messages_threads"] = new(McpScopes.EmailRead) { Any = ReadMessages },
        ["messages_search"] = new(McpScopes.EmailRead) { Any = ReadMessages },
        ["messages_reprocess"] = new(McpScopes.Reprocess),
        ["messages_get"] = new(McpScopes.EmailRead) { Any = ReadMessages },
        ["messages_thread_get"] = new(McpScopes.EmailRead) { Any = ReadMessages },
        ["messages_attachment_get"] = new(McpScopes.EmailRead),
        ["messages_labels_list"] = new(McpScopes.EmailRead),
        ["messages_drafts_list"] = new(McpScopes.EmailRead) { Any = ReadMessages },
        ["messages_draft_get"] = new(McpScopes.EmailRead) { Any = ReadMessages },
        ["messages_draft_create"] = new(McpScopes.EmailWrite) { Any = WriteMessages },
        ["messages_draft_update"] = new(McpScopes.EmailWrite) { Any = WriteMessages },
        ["messages_draft_delete"] = new(McpScopes.EmailSend)
        {
            Any = [McpScopes.EmailSend, McpScopes.SmsWrite],
        },
        ["messages_link"] = new(McpScopes.EmailWrite) { Any = WriteMessages },
        ["messages_label_create"] = new(McpScopes.EmailWrite),
        ["messages_label_update"] = new(McpScopes.EmailWrite),
        ["messages_label_delete"] = new(McpScopes.EmailWrite),
        ["messages_modify"] = new(McpScopes.EmailWrite),
        ["messages_send"] = new(McpScopes.EmailSend) { Any = SendMessages },
        ["messages_reply"] = new(McpScopes.EmailSend) { Any = SendMessages },
        ["messages_forward"] = new(McpScopes.EmailSend),
        ["messages_trash"] = new(McpScopes.EmailSend),
        // Text messages stay out of the tools that cover several areas.
        ["today_context"] = new(McpScopes.PlanningRead) { Any = OverviewScopes },
        ["search_all"] = new(McpScopes.PlanningRead) { Any = OverviewScopes },
        ["changes_since"] = new(McpScopes.PlanningRead) { Any = [.. OverviewScopes, McpScopes.ActivityRead] },
        ["activity_list"] = new(McpScopes.ActivityRead),
        ["activity_append"] = new(McpScopes.ActivityWrite),
    };

    // Whether the request is one that returns the instructions: initialize for clients of the revision 2025-11-25 and
    // earlier, server/discover for those of 2026-07-28 and later.
    internal static bool ReturnsInstructions(HttpContext context) => context.Items[OpeningKey] is true;

    // Whether a call needs a recent read of the memory first: a change to the planner or to the memory by an assistant whose
    // user confirmed DayByDay as their central memory. An assistant that may not read the questions and answers would never
    // get past the refusal, so it is left alone.
    private static bool NeedsMemory(Tool tool, McpPrincipal principal) =>
        principal.CentralMemory == true
        && tool.Scope is McpScopes.PlanningWrite or McpScopes.MemoryWrite or McpScopes.Reprocess
        && Allows(principal.Scopes, McpInvocation.MemoryTool);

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

    // The user whose address the request used. The connector routing sets it from the request line and nothing else can.
    public static Guid? AddressUser(HttpContext context) =>
        context.Items.TryGetValue(McpAddress.ItemKey, out var value) && value is Guid user ? user : null;

    // The caller's OAuth access token must belong to the user the address names.
    public static async Task<McpPrincipal> Authenticate(HttpRequest request, CancellationToken ct)
    {
        var address = AddressUser(request.HttpContext) ?? throw ApiErrorException.Denied;
        var server = request.HttpContext.RequestServices.GetRequiredService<IOAuthService>();
        return await server.Authenticate(Token(request), address, ct) is { } oauth
            ? new McpPrincipal(
                oauth.UserId,
                oauth.GrantId,
                oauth.ClientId,
                oauth.ClientName,
                oauth.Scopes,
                oauth.CentralMemory
            )
            : throw ApiErrorException.Denied;
    }

    // The scopes go along, so that a step that only knows an ID can check what the assistant may do with its record.
    public static ClaimsPrincipal Acting(string type, Guid userId, string agent, params string[] scopes) =>
        new(
            new ClaimsIdentity(
                [
                    new Claim(RequestUser.Claim, userId.ToString("D")),
                    new Claim(RequestUser.AgentClaim, agent),
                    .. scopes.Select(scope => new Claim(RequestUser.ScopeClaim, scope)),
                ],
                type
            )
        );

    public static async Task Validate(HttpRequest request, CancellationToken ct)
    {
        var principal = await Authenticate(request, ct);
        // Everything after this point, including the activity a rejection records, acts for the connection's user.
        request.HttpContext.User = Acting("Mcp", principal.UserId, principal.ClientName, principal.Scopes);
        request.HttpContext.Items[typeof(McpPrincipal)] = principal;
        var scopes = principal.Scopes;
        // Authenticate before raising the bound. The tool named in the body must then fit its own bound.
        var limit =
            scopes.Contains(McpScopes.EmailSend) || scopes.Contains(McpScopes.EmailWrite) ? MaxMailBody
            : scopes.Contains(McpScopes.MemoryWrite) || scopes.Contains(McpScopes.PlanningWrite)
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
                    or "tasks_batch_delete"
                    or "events_batch_delete"
                    or "questions_batch_create"
                    or "questions_batch_update" => MaxBatchBody,
                    _ when MailUploads.Contains(action) => scopes.Contains(McpScopes.EmailSend)
                    || scopes.Contains(McpScopes.EmailWrite)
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
            request.HttpContext.Items[OpeningKey] = method is "initialize" or "server/discover";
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
            await Reject(
                service,
                action,
                ApiErrorException.MissingScope(string.Join(" or ", tool.Any ?? [tool.Scope])),
                ct
            );
        }

        var args = parameters.TryGetProperty("arguments", out var sent) ? sent : Nothing;
        if (args.ValueKind != JsonValueKind.Object)
        {
            await Reject(
                service,
                action,
                ApiErrorException.Rejected("invalid_arguments", "arguments", "Send an object."),
                ct
            );
        }

        var key = Text(args, "idempotencyKey");
        var detail = Text(args, "detail");
        // Sending acts as the user towards other people, so it needs a reason as every change does.
        var required =
            tool.Scope == McpScopes.Reprocess
            || tool.Scope.EndsWith(":write", StringComparison.Ordinal)
            || tool.Scope.EndsWith(":send", StringComparison.Ordinal);
        // The tool answers with what is wrong instead of failing the request, so the assistant can correct it and retry.
        var rejected =
            (required || Sent(args, "detail")) && !ActivityDetail.Valid(detail)
                ? ApiErrorException.Rejected("invalid_detail", "detail", ActivityDetail.Rule)
            : Sent(args, "idempotencyKey") && !McpIdempotencyRules.ValidKey(key)
                ? ApiErrorException.Rejected(
                    "invalid_idempotency_key",
                    "idempotencyKey",
                    McpIdempotencyRules.KeyRule
                )
            : McpArguments.Check(Schema(request, action), args);

        request.HttpContext.Items[typeof(McpInvocation)] = new McpInvocation(
            action,
            McpTarget.Describe(action, args),
            // A rejected detail can hold a credential, so the log never keeps it.
            ActivityDetail.Valid(detail)
                ? detail!.Trim()
                : ""
        )
        {
            Rejected = rejected,
            Key = rejected == null ? key : null,
            Hash = rejected == null && key != null ? Digest(args, Shown(action, scopes)) : null,
            Principal = principal,
            NeedsMemory = NeedsMemory(tool, principal),
        };
    }

    private static readonly JsonElement Nothing = JsonSerializer.SerializeToElement(new { });

    // Null stands for an absent value wherever the schema allows it.
    private static bool Sent(JsonElement args, string name) =>
        args.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null;

    private static JsonElement Schema(HttpRequest request, string name) =>
        request
            .HttpContext.RequestServices.GetRequiredService<IOptions<McpServerOptions>>()
            .Value.ToolCollection![name]
            .ProtocolTool.InputSchema;

    // What a message tool returns depends on what the assistant may read, so the permissions belong to the request. The
    // stored answer of a call with other permissions is never given to this one.
    private static string[] Shown(string action, string[] scopes) =>
        action.StartsWith("messages_", StringComparison.Ordinal) ? scopes : [];

    // The same request in any property order gives the same digest. Detail and the key itself are not part of it.
    private static string Digest(JsonElement args, string[] scopes)
    {
        using var hash = SHA256.Create();
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            Canonical(writer, args, root: true);
        }
        foreach (var scope in scopes.Order(StringComparer.Ordinal))
        {
            buffer.Write(Encoding.UTF8.GetBytes("\n" + scope));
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

    // A call that never reaches a tool: a missing permission, or arguments that no tool could read.
    private static async Task Reject(
        IActivityService service,
        string action,
        ApiErrorException error,
        CancellationToken ct
    )
    {
        var id = await service.Start(action, "", "", ct);
        await McpInvocation.Finish(service, id, "failed", "", error.Message);
        throw error;
    }
}
