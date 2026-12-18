using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Portal.Business.TaskItem.Abstractions;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Security.Common.Persistence.Abstractions;
using ModelContextProtocol.Server;
using System.Text.Json;

namespace DayByDay.Host.Mcp;

public sealed class Muse
{
    [McpServerTool(Name = "today_get", ReadOnly = true, Destructive = false, OpenWorld = false, Idempotent = true, UseStructuredContent = true)]
    public static async Task<TodayDto> Today(ITaskItemService service, IMuseGrantStore grants, IHttpContextAccessor http, CancellationToken ct)
    {
        var bearer = http.HttpContext!.Request.Headers.Authorization.ToString();
        await grants.CheckBearer(bearer, ct);
        var response = await service.Today(ct);
        await grants.CheckBearer(bearer, ct);
        return response;
    }
    [McpServerResource(UriTemplate = "daybyday://planning/today", MimeType = "application/json", Name = "today")]
    public static async Task<string> Read(ITaskItemService service, IMuseGrantStore grants, IHttpContextAccessor http, CancellationToken ct)
        => JsonSerializer.Serialize(await Today(service, grants, http, ct), JsonSerializerOptions.Web);

    public static async Task Validate(HttpRequest request, CancellationToken ct)
    {
        if (request.QueryString.HasValue || request.Method != "POST" || !request.HasJsonContentType())
            throw new ApiErrorException("invalid_mcp", 400);
        request.EnableBuffering(65536, 65536);
        using var doc = await JsonDocument.ParseAsync(request.Body, new JsonDocumentOptions { MaxDepth = 12, AllowDuplicateProperties = false }, ct);
        request.Body.Position = 0;
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("method", out var method) ||
            method.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(method.GetString()))
            throw new ApiErrorException("invalid_mcp", 400);
        if (method.GetString() != "tools/call")
            return;
        if (!root.TryGetProperty("params", out var parameters) || parameters.ValueKind != JsonValueKind.Object)
            throw new ApiErrorException("invalid_mcp", 400);
        if (parameters.TryGetProperty("arguments", out var args) &&
            (args.ValueKind != JsonValueKind.Object || args.EnumerateObject().Any()))
            throw new ApiErrorException("invalid_arguments", 422);
    }
}
