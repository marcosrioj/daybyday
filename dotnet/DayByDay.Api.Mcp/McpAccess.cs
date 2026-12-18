using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Api.Mcp;

public static class McpAccess
{
    public const string Path = "/api/mcp";
    private const int MaxBody = 65536;

    private sealed record Tool(string Scope, params string[] Arguments);

    private static readonly Dictionary<string, Tool> Tools = new(StringComparer.Ordinal)
    {
        ["tasks_list"] = new(McpScopes.PlanningRead, "listId", "offset", "limit"),
        ["task_create"] = new(McpScopes.PlanningWrite, "task"),
        ["task_update"] = new(McpScopes.PlanningWrite, "id", "task"),
        ["task_delete"] = new(McpScopes.PlanningWrite, "id", "listId", "etag"),
        ["events_list"] = new(McpScopes.PlanningRead, "from", "to", "zone", "offset", "limit"),
        ["event_create"] = new(McpScopes.PlanningWrite, "event"),
        ["event_update"] = new(McpScopes.PlanningWrite, "event"),
        ["event_delete"] = new(McpScopes.PlanningWrite, "id", "etag"),
        ["routines_list"] = new(McpScopes.AutomationRead),
        ["routine_preview"] = new(McpScopes.AutomationRead, "cron", "zone"),
        ["runs_list"] = new(McpScopes.AutomationRead),
        ["routine_create"] = new(McpScopes.AutomationWrite, "routine"),
        ["routine_update"] = new(McpScopes.AutomationWrite, "routine"),
        ["run_request"] = new(McpScopes.AutomationWrite, "routineId", "id", "simulate"),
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
        if (
            request.QueryString.HasValue
            || request.Method != "POST"
            || !request.HasJsonContentType()
            || request.Headers.ContainsKey("Content-Encoding")
            || request.ContentLength > MaxBody
        )
        {
            throw new ApiErrorException("invalid_mcp", 400);
        }

        request.EnableBuffering(MaxBody, MaxBody);
        using var doc = await Read(request.Body, ct);
        request.Body.Position = 0;
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || Text(root, "method") is not { Length: > 0 } method)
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

        if (!root.TryGetProperty("params", out var parameters) || Text(parameters, "name") is not { } action)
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

        var detail = Text(args, "detail");
        var required =
            tool.Scope is McpScopes.PlanningWrite or McpScopes.AutomationWrite or McpScopes.ActivityWrite;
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
        catch (IOException)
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
