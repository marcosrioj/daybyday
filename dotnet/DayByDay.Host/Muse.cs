using DayByDay.Planning;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Security;
using ModelContextProtocol.Server;
using System.Text.Json;

namespace DayByDay.Host;

public sealed class Muse
{
    [McpServerTool(Name = "today_get", ReadOnly = true, Destructive = false, OpenWorld = false, Idempotent = true, UseStructuredContent = true)]
    public static async Task<TodayDto> Today(TaskItemService service, Access access, IHttpContextAccessor http, CancellationToken ct)
    {
        var bearer = http.HttpContext!.Request.Headers.Authorization.ToString();
        await access.CheckBearer(bearer, ct);
        var response = await service.Today(ct);
        await access.CheckBearer(bearer, ct);
        return response;
    }
    [McpServerResource(UriTemplate = "daybyday://planning/today", MimeType = "application/json", Name = "today")]
    public static async Task<string> Read(TaskItemService service, Access access, IHttpContextAccessor http, CancellationToken ct)
        => JsonSerializer.Serialize(await Today(service, access, http, ct), JsonSerializerOptions.Web);

    public static async Task Validate(HttpRequest request, CancellationToken ct)
    {
        if (request.QueryString.HasValue || request.Method != "POST" || !request.HasJsonContentType())
            throw new ApiErrorException("invalid_mcp", 400);
        request.EnableBuffering(65536, 65536);
        using var doc = await JsonDocument.ParseAsync(request.Body, new JsonDocumentOptions { MaxDepth = 12, AllowDuplicateProperties = false }, ct);
        request.Body.Position = 0;
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("method", out var method))
            throw new ApiErrorException("invalid_mcp", 400);
        if (method.GetString() == "tools/call" && root.TryGetProperty("params", out var p) && p.TryGetProperty("arguments", out var args)
           && (args.ValueKind != JsonValueKind.Object || args.EnumerateObject().Any()))
            throw new ApiErrorException("invalid_arguments", 422);
    }
}
