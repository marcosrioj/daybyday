using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;

namespace DayByDay.Planning.Business.TaskItem.Google;

internal sealed class GoogleTaskOccurrences(HttpClient client, IGoogleOccurrenceCredentials credentials)
{
    private const string Endpoint = "https://tasksmcp.googleapis.com/mcp/v1self";
    private const string Protocol = "2026-07-28";
    private const int MaxPages = 50;
    private const int PageSize = 100;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        AllowDuplicateProperties = false,
        MaxDepth = 32,
    };

    private sealed record Message(string Jsonrpc, int? Id, string? Method, Failure? Error, Result? Result);

    private sealed record Failure(int Code);

    private sealed record Result(bool IsError, string? ResultType, Page? StructuredContent, Block[]? Content);

    private sealed record Block(string Type, string? Text);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed record Page(Entry[]? Tasks, string? NextPageToken);

    private sealed record Entry(
        string Id,
        string? Title,
        DateOnly? ScheduledDate,
        bool Completed,
        bool Deleted,
        GoogleTaskRecurrence? RecurrenceRule,
        string? Link,
        DateTimeOffset? LastModified,
        string? TaskListId,
        string? Description,
        string? ScheduledTime,
        string? TimeZone
    );

    // Compare this metadata only between MCP results. Keep it out of the public schedule projection.
    internal sealed record ScheduledTask(
        GoogleTaskOccurrenceDto Occurrence,
        GoogleTaskRecurrence? Rule,
        string? TaskListId,
        string Description,
        string ScheduledTime,
        string TimeZone
    );

    public async Task<GoogleTaskOccurrencePageDto> List(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var rows = await Read(from, to, ct);
        return new(
            rows != null,
            rows?.Select(row => row.Occurrence)
                .DistinctBy(row => (row.Id, row.ScheduledDate))
                .OrderBy(row => row.ScheduledDate)
                .ThenBy(row => row.Title, StringComparer.Ordinal)
                .ThenBy(row => row.Id, StringComparer.Ordinal)
                .ToArray()
                ?? []
        );
    }

    // Retain duplicate rows for verification so an ambiguous response cannot authorize a write.
    internal async Task<List<ScheduledTask>> ReadDay(DateOnly day, CancellationToken ct) =>
        await Read(day, day.AddDays(1), ct) ?? [];

    // Every scheduled row between two dates, or null when the account is not connected.
    internal Task<List<ScheduledTask>?> ReadRange(DateOnly from, DateOnly to, CancellationToken ct) =>
        Read(from, to, ct);

    private async Task<List<ScheduledTask>?> Read(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (from == default || to.DayNumber - from.DayNumber is < 1 or > 62)
        {
            throw new ApiErrorException("invalid_calendar_range");
        }
        ct.ThrowIfCancellationRequested();
        var token = await credentials.GetAccessToken(ct);
        if (token == null)
        {
            return null;
        }
        var rows = new List<ScheduledTask>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? pageToken = null;
        try
        {
            for (var id = 1; id <= MaxPages; id++)
            {
                var page = await ReadPage(from, to, pageToken, id, token, ct);
                if (page.Tasks is { Length: > PageSize })
                {
                    throw Limit();
                }
                foreach (var entry in page.Tasks ?? [])
                {
                    ct.ThrowIfCancellationRequested();
                    if (entry == null)
                    {
                        throw Unavailable();
                    }
                    if (entry.Deleted || entry.ScheduledDate is not { } day || day < from || day >= to)
                    {
                        continue;
                    }
                    if (
                        string.IsNullOrWhiteSpace(entry.Id)
                        || entry.Id.Length > 1024
                        || entry.Id.Any(char.IsControl)
                    )
                    {
                        throw Unavailable();
                    }
                    // MCP IDs and REST IDs are unrelated. The slash also prevents REST writes.
                    var occurrence = new GoogleTaskOccurrenceDto(
                        "mcp/" + entry.Id,
                        entry.Title ?? "",
                        day,
                        entry.Completed,
                        entry.RecurrenceRule?.Describe(day),
                        GoogleLink.ToTask(entry.Link),
                        entry.LastModified?.ToUniversalTime(),
                        true,
                        entry.Completed ? null : entry.RecurrenceRule?.NextDate(day),
                        entry.RecurrenceRule?.CountLimit != null
                    );
                    rows.Add(
                        new(
                            occurrence,
                            entry.RecurrenceRule,
                            entry.TaskListId,
                            entry.Description ?? "",
                            entry.ScheduledTime ?? "",
                            entry.TimeZone ?? ""
                        )
                    );
                }
                pageToken = page.NextPageToken;
                if (string.IsNullOrEmpty(pageToken))
                {
                    return rows;
                }
                if (pageToken.Length > 8192 || !seen.Add(pageToken))
                {
                    throw Unavailable();
                }
            }
            throw Limit();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw Unavailable();
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException)
        {
            throw Unavailable();
        }
    }

    private async Task<Page> ReadPage(
        DateOnly from,
        DateOnly to,
        string? pageToken,
        int id,
        string token,
        CancellationToken ct
    )
    {
        // Google's scheduled-date filter is inclusive at both ends, independent of time zone.
        var filter = new
        {
            state = "ALL",
            includeDeleted = false,
            timeFilter = new
            {
                property = "SCHEDULED_TIME",
                startDate = from,
                endDate = to.AddDays(-1),
            },
        };
        var body = new
        {
            jsonrpc = "2.0",
            id,
            method = "tools/call",
            @params = new
            {
                name = "list_tasks",
                arguments = new
                {
                    filter,
                    pageSize = PageSize,
                    pageToken,
                },
                _meta = new Dictionary<string, object>
                {
                    ["io.modelcontextprotocol/protocolVersion"] = Protocol,
                    ["io.modelcontextprotocol/clientInfo"] = new { name = "DayByDay", version = "1.0" },
                    ["io.modelcontextprotocol/clientCapabilities"] = new { },
                },
            },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(body, options: Json),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        request.Headers.AcceptLanguage.ParseAdd("en-CA");
        request.Headers.Add("MCP-Protocol-Version", Protocol);
        request.Headers.Add("Mcp-Method", body.method);
        request.Headers.Add("Mcp-Name", body.@params.name);
        using var response = await client.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => new ApiErrorException("google_reconnect", 503),
                HttpStatusCode.Forbidden => Denied(),
                _ => Unavailable(),
            };
        }

        var content = response.Content;
        await using var stream = await content.ReadAsStreamAsync(ct);
        switch (content.Headers.ContentType?.MediaType)
        {
            case "application/json":
                return ReadResult(await JsonSerializer.DeserializeAsync<Message>(stream, Json, ct), id);
            case "text/event-stream":
                await foreach (var item in SseParser.Create(stream).EnumerateAsync(ct))
                {
                    if (string.IsNullOrWhiteSpace(item.Data))
                    {
                        continue;
                    }
                    var message = JsonSerializer.Deserialize<Message>(item.Data, Json);
                    if (
                        message is { Id: null, Method: not null }
                        && message.Method.StartsWith("notifications/", StringComparison.Ordinal)
                    )
                    {
                        continue;
                    }
                    return ReadResult(message, id);
                }
                break;
        }
        throw Unavailable();
    }

    private static Page ReadResult(Message? message, int id)
    {
        if (message is not { Jsonrpc: "2.0", Method: null } || message.Id != id)
        {
            throw Unavailable();
        }
        if (message.Error?.Code is -32021 or 403 || message.Result?.ResultType == "input_required")
        {
            throw Denied();
        }
        if (
            message.Error != null
            || message.Result is not { IsError: false, ResultType: null or "complete" } result
        )
        {
            throw Unavailable();
        }
        if (result.StructuredContent != null)
        {
            return result.StructuredContent;
        }
        if (result.Content is [{ Type: "text", Text: { } text }])
        {
            return JsonSerializer.Deserialize<Page>(text, Json) ?? throw Unavailable();
        }
        throw Unavailable();
    }

    private static ApiErrorException Denied() => new("google_task_occurrences_denied");

    private static ApiErrorException Limit() => new("google_tasks_limit");

    private static ApiErrorException Unavailable() => new("google_task_occurrences_unavailable", 502);
}
