using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Planning.Business.TaskItem;
using DayByDay.Security.Common.Persistence.Models;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Api.Mcp;

public static class McpAccess
{
    public const string Path = "/api/mcp";

    private sealed record Tool(string Scope, params string[] Arguments);

    private static readonly Dictionary<string, Tool> Tools = new(StringComparer.Ordinal)
    {
        ["today_get"] = new(McpScopes.TodayRead),
        ["items_list"] = new(McpScopes.PlanningRead, "offset", "limit"),
        ["item_history"] = new(McpScopes.PlanningRead, "id"),
        ["item_create"] = new(McpScopes.PlanningWrite, "item"),
        ["item_update"] = new(McpScopes.PlanningWrite, "item"),
        ["routines_list"] = new(McpScopes.AutomationRead),
        ["routine_preview"] = new(McpScopes.AutomationRead, "cron", "zone"),
        ["runs_list"] = new(McpScopes.AutomationRead),
        ["routine_create"] = new(McpScopes.AutomationWrite, "routine"),
        ["routine_update"] = new(McpScopes.AutomationWrite, "routine"),
        ["run_request"] = new(McpScopes.AutomationWrite, "routineId", "id", "simulate"),
    };

    internal static bool Allows(Grant grant, string? name) =>
        name != null
        && Tools.TryGetValue(name, out var tool)
        && (LocalTaskFixture.Enabled || tool.Scope is not (McpScopes.PlanningRead or McpScopes.PlanningWrite))
        && grant.Scopes.Contains(tool.Scope);

    internal static bool CanRead(Grant grant, string? uri) =>
        uri == PlanningTools.TodayUri && grant.Scopes.Contains(McpScopes.TodayRead);

    public static async Task<string> Validate(HttpRequest request, Grant grant, CancellationToken ct)
    {
        if (
            request.QueryString.HasValue
            || request.Method != "POST"
            || !request.HasJsonContentType()
            || request.Headers.ContainsKey("Content-Encoding")
        )
        {
            throw new ApiErrorException("invalid_mcp", 400);
        }

        request.EnableBuffering(65536, 65536);
        using var doc = await JsonDocument.ParseAsync(
            request.Body,
            new JsonDocumentOptions { MaxDepth = 12, AllowDuplicateProperties = false },
            ct
        );
        request.Body.Position = 0;
        var root = doc.RootElement;
        if (
            root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("method", out var method)
            || method.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(method.GetString())
        )
        {
            throw new ApiErrorException("invalid_mcp", 400);
        }

        if (method.GetString() is not ("tools/call" or "resources/read"))
        {
            return "mcp.protocol";
        }

        if (
            !root.TryGetProperty("params", out var parameters)
            || parameters.ValueKind != JsonValueKind.Object
        )
        {
            throw new ApiErrorException("invalid_mcp", 400);
        }

        var read = method.GetString() == "resources/read";
        if (
            !parameters.TryGetProperty(read ? "uri" : "name", out var target)
            || target.ValueKind != JsonValueKind.String
        )
        {
            throw new ApiErrorException("invalid_mcp", 400);
        }

        var name = target.GetString()!;
        if (!(read ? CanRead(grant, name) : Allows(grant, name)))
        {
            throw new ApiErrorException("insufficient_scope", 403);
        }

        if (read)
        {
            return "mcp.today";
        }

        if (
            parameters.TryGetProperty("arguments", out var args)
            && (
                args.ValueKind != JsonValueKind.Object
                || args.EnumerateObject()
                    .Any(arg =>
                        !Tools[name].Arguments.Contains(arg.Name) || arg.Value.ValueKind == JsonValueKind.Null
                    )
            )
        )
        {
            throw new ApiErrorException("invalid_arguments", 422);
        }

        return "mcp." + name;
    }
}
