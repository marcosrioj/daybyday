using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Constants;

namespace DayByDay.Assistant.Business.OpenAi.Inference;

// One strict-schema request through the public Responses API, billed to the ChatGPT plan or to the
// OpenAI Platform account that owns the key. Only a validated terminal event counts.
internal sealed class OpenAiResponses(HttpClient client)
{
    private const int MaxEvents = 2 * 1024 * 1024;
    private static readonly JsonDocumentOptions Strict = new()
    {
        MaxDepth = 64,
        AllowDuplicateProperties = false,
    };

    public async Task<string> Create(
        OpenAiConnection connection,
        string model,
        string? effort,
        OpenAiPrompt prompt,
        TimeSpan deadline,
        CancellationToken ct
    )
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["instructions"] = prompt.Instructions,
            ["input"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt.Input }),
            ["text"] = new JsonObject
            {
                ["format"] = new JsonObject
                {
                    ["type"] = "json_schema",
                    ["name"] = prompt.SchemaName,
                    ["strict"] = true,
                    ["schema"] = prompt.Schema.DeepClone(),
                },
            },
            ["stream"] = true,
            ["store"] = false,
        };
        if (effort != null)
        {
            body["reasoning"] = new JsonObject { ["effort"] = effort };
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, OpenAiApi.Base + "/responses")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.Token);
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
                throw Failure(connection.Provider, response.StatusCode);
            }
            // Plan streams can arrive without a Content-Type. Their events still carry errors such as quota.
            if (response.Content.Headers.ContentType?.MediaType is { } media && media != "text/event-stream")
            {
                throw Unknown();
            }
            await response.Content.LoadIntoBufferAsync(MaxEvents, timeout.Token);
            return Parse(connection.Provider, await response.Content.ReadAsStringAsync(timeout.Token));
        }
        catch (Exception error)
            when (error is HttpRequestException or IOException
                || error is OperationCanceledException && !ct.IsCancellationRequested
            )
        {
            // The request may have consumed allowance. Never replay it automatically.
            throw error is OperationCanceledException
                ? new ApiErrorException("openai_timeout", 504)
                : Unknown();
        }
    }

    // The plan and a Platform key fail differently: a plan asks for a new sign-in, a key must be replaced.
    internal static ApiErrorException Failure(string provider, HttpStatusCode status)
    {
        var plan = provider == OpenAiProviders.ChatGpt;
        return (int)status switch
        {
            401 => plan
                ? new ApiErrorException("chatgpt_reconnect", 503)
                : new ApiErrorException("openai_key_invalid"),
            403 => new ApiErrorException(plan ? "chatgpt_plan_disabled" : "openai_key_denied"),
            429 => new ApiErrorException(plan ? "chatgpt_quota" : "openai_quota", 429),
            >= 500 => new ApiErrorException("openai_unavailable", 503),
            _ => new ApiErrorException("openai_rejected"),
        };
    }

    // Codes reported inside a stream after the request was accepted.
    internal static ApiErrorException Streamed(string provider, string? code) =>
        code switch
        {
            "subscription_sharing_usage_limit_exceeded" => new ApiErrorException("chatgpt_quota", 429),
            "rate_limit_exceeded" or "insufficient_quota" => new ApiErrorException(
                provider == OpenAiProviders.ChatGpt ? "chatgpt_quota" : "openai_quota",
                429
            ),
            "subscription_sharing_usage_unavailable" or "server_error" => new ApiErrorException(
                "openai_unavailable",
                503
            ),
            _ => new ApiErrorException("openai_failed", 502),
        };

    private static ApiErrorException Unknown() => new("openai_outcome_unknown", 502);

    // Return the single JSON object produced for the strict schema, or a stable failure code.
    internal static string Parse(string provider, string events)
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
            switch (OpenAiApi.Text(parsed, "type"))
            {
                case "error":
                case "response.failed":
                    var failure = parsed.TryGetProperty("response", out var failed) ? failed : parsed;
                    var detail =
                        failure.TryGetProperty("error", out var error)
                        && error.ValueKind == JsonValueKind.Object
                            ? error
                            : failure;
                    throw Streamed(provider, OpenAiApi.Text(detail, "code"));
                case "response.incomplete":
                    throw new ApiErrorException("openai_incomplete", 502);
                case "response.refusal.done":
                    throw new ApiErrorException("openai_refused");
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
            OpenAiApi.Text(response, "status") != "completed"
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
        var messages = output.Where(item => OpenAiApi.Text(item, "type") != "reasoning").ToList();
        if (
            messages is not [var message]
            || OpenAiApi.Text(message, "type") != "message"
            || OpenAiApi.Text(message, "role") != "assistant"
            || !message.TryGetProperty("content", out var content)
            || content.ValueKind != JsonValueKind.Array
            || content.GetArrayLength() != 1
        )
        {
            throw new ApiErrorException("openai_invalid_output", 502);
        }
        var part = content[0];
        if (OpenAiApi.Text(part, "type") == "refusal")
        {
            throw new ApiErrorException("openai_refused");
        }
        if (OpenAiApi.Text(part, "type") != "output_text" || OpenAiApi.Text(part, "text") is not { } text)
        {
            throw new ApiErrorException("openai_invalid_output", 502);
        }
        try
        {
            using var result = JsonDocument.Parse(text, Strict);
            if (result.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new ApiErrorException("openai_invalid_output", 502);
            }
        }
        catch (JsonException)
        {
            throw new ApiErrorException("openai_invalid_output", 502);
        }
        return text;
    }
}
