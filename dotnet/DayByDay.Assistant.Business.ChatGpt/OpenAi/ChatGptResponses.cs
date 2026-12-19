using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Assistant.Business.ChatGpt.OpenAi;

// Plan-billed inference through the public Responses API. Only a validated terminal event counts.
internal sealed class ChatGptResponses(HttpClient client)
{
    private const int MaxEvents = 2 * 1024 * 1024;
    private static readonly JsonDocumentOptions Strict = new()
    {
        MaxDepth = 64,
        AllowDuplicateProperties = false,
    };

    public async Task<string> Create(
        string token,
        string model,
        string? effort,
        string instructions,
        string input,
        string schemaName,
        JsonObject schema,
        TimeSpan deadline,
        CancellationToken ct
    )
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["instructions"] = instructions,
            ["input"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = input }),
            ["text"] = new JsonObject
            {
                ["format"] = new JsonObject
                {
                    ["type"] = "json_schema",
                    ["name"] = schemaName,
                    ["strict"] = true,
                    ["schema"] = schema.DeepClone(),
                },
            },
            ["stream"] = true,
            ["store"] = false,
        };
        if (effort != null)
        {
            body["reasoning"] = new JsonObject { ["effort"] = effort };
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, ChatGptAccount.Resource + "/responses")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(deadline);
        try
        {
            using var response = await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token
            );
            if (!response.IsSuccessStatusCode)
            {
                throw Failure(response.StatusCode);
            }
            // Plan streams can arrive without a Content-Type. Their events still carry errors such as quota.
            if (response.Content.Headers.ContentType?.MediaType is { } media && media != "text/event-stream")
            {
                throw Unknown();
            }
            await response.Content.LoadIntoBufferAsync(MaxEvents, timeout.Token);
            return Parse(await response.Content.ReadAsStringAsync(timeout.Token));
        }
        catch (Exception error)
            when (error is HttpRequestException or IOException
                || error is OperationCanceledException && !ct.IsCancellationRequested
            )
        {
            // The request may have consumed allowance. Never replay it automatically.
            throw error is OperationCanceledException
                ? new ApiErrorException("chatgpt_timeout", 504)
                : Unknown();
        }
    }

    internal static ApiErrorException Failure(HttpStatusCode status) =>
        (int)status switch
        {
            401 => new ApiErrorException("chatgpt_reconnect", 503),
            403 => new ApiErrorException("chatgpt_plan_disabled"),
            429 => new ApiErrorException("chatgpt_quota", 429),
            >= 500 => new ApiErrorException("chatgpt_unavailable", 503),
            _ => new ApiErrorException("chatgpt_rejected"),
        };

    private static ApiErrorException Unknown() => new("chatgpt_outcome_unknown", 502);

    // Return the single JSON object produced for the strict schema, or a stable failure code.
    internal static string Parse(string events)
    {
        var lines = new List<string>();
        var items = new List<JsonElement>();
        // A final blank line flushes an event that ends without one.
        foreach (var raw in events.Split('\n').Append(""))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                lines.Add(line[5..].TrimStart());
                continue;
            }
            if (line.Length != 0 || lines.Count == 0)
            {
                continue;
            }
            var data = string.Join('\n', lines);
            lines.Clear();
            if (data == "[DONE]")
            {
                break;
            }
            JsonElement parsed;
            try
            {
                parsed = JsonElement.Parse(data, Strict);
            }
            catch (JsonException)
            {
                throw Unknown();
            }
            switch (ChatGptAccount.Text(parsed, "type"))
            {
                case "error":
                case "response.failed":
                    var failure = parsed.TryGetProperty("response", out var failed) ? failed : parsed;
                    var detail =
                        failure.TryGetProperty("error", out var error)
                        && error.ValueKind == JsonValueKind.Object
                            ? error
                            : failure;
                    throw ChatGptAccount.Text(detail, "code") switch
                    {
                        "subscription_sharing_usage_limit_exceeded" or "rate_limit_exceeded" =>
                            new ApiErrorException("chatgpt_quota", 429),
                        "subscription_sharing_usage_unavailable" => new ApiErrorException(
                            "chatgpt_unavailable",
                            503
                        ),
                        _ => new ApiErrorException("chatgpt_failed", 502),
                    };
                case "response.incomplete":
                    throw new ApiErrorException("chatgpt_incomplete", 502);
                case "response.refusal.done":
                    throw new ApiErrorException("chatgpt_refused");
                case "response.output_item.done":
                    if (parsed.TryGetProperty("item", out var item) && item.ValueKind == JsonValueKind.Object)
                    {
                        items.Add(item.Clone());
                    }
                    break;
                case "response.completed":
                    return Completed(parsed.GetProperty("response"), items);
            }
        }
        throw Unknown();
    }

    private static string Completed(JsonElement response, List<JsonElement> streamed)
    {
        if (
            ChatGptAccount.Text(response, "status") != "completed"
            || response.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null
        )
        {
            throw Unknown();
        }
        var output =
            response.TryGetProperty("output", out var listed)
            && listed.ValueKind == JsonValueKind.Array
            && listed.GetArrayLength() > 0
                ? listed.EnumerateArray().ToList()
                : streamed;
        var messages = output.Where(item => ChatGptAccount.Text(item, "type") != "reasoning").ToList();
        if (
            messages is not [var message]
            || ChatGptAccount.Text(message, "type") != "message"
            || ChatGptAccount.Text(message, "role") != "assistant"
            || !message.TryGetProperty("content", out var content)
            || content.ValueKind != JsonValueKind.Array
            || content.GetArrayLength() != 1
        )
        {
            throw new ApiErrorException("chatgpt_invalid_output", 502);
        }
        var part = content[0];
        if (ChatGptAccount.Text(part, "type") == "refusal")
        {
            throw new ApiErrorException("chatgpt_refused");
        }
        if (
            ChatGptAccount.Text(part, "type") != "output_text"
            || ChatGptAccount.Text(part, "text") is not { } text
        )
        {
            throw new ApiErrorException("chatgpt_invalid_output", 502);
        }
        try
        {
            using var result = JsonDocument.Parse(text, Strict);
            if (result.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new ApiErrorException("chatgpt_invalid_output", 502);
            }
        }
        catch (JsonException)
        {
            throw new ApiErrorException("chatgpt_invalid_output", 502);
        }
        return text;
    }
}
