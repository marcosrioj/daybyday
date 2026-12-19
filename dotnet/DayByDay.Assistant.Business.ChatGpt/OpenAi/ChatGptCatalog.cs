using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Dtos.ChatGpt;

namespace DayByDay.Assistant.Business.ChatGpt.OpenAi;

// The account catalogue decides which models this plan can use. Keep the provider's order.
internal sealed partial class ChatGptCatalog(HttpClient client)
{
    internal static readonly string[] Fixed = ["none", "minimal", "low", "medium", "high", "xhigh", "max"];
    private const int MaxModels = 1000;

    [GeneratedRegex(@"\A[A-Za-z0-9._:-]{1,100}\z")]
    private static partial Regex Slug();

    public async Task<ChatGptModelDto[]> List(string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ChatGptAccount.Resource + "/models");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, ct);
        }
        catch (Exception error)
            when (error is HttpRequestException
                || error is OperationCanceledException && !ct.IsCancellationRequested
            )
        {
            throw new ApiErrorException("chatgpt_unavailable", 503);
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw ChatGptResponses.Failure(response.StatusCode);
            }
            try
            {
                return Parse(
                    JsonElement.Parse(
                        await response.Content.ReadAsByteArrayAsync(ct),
                        new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false }
                    )
                );
            }
            catch (Exception error)
                when (error is JsonException or InvalidOperationException or KeyNotFoundException)
            {
                throw new ApiErrorException("chatgpt_unavailable", 503);
            }
        }
    }

    internal static ChatGptModelDto[] Parse(JsonElement root)
    {
        var entries = root.GetProperty("models");
        if (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() > MaxModels)
        {
            throw new InvalidOperationException("Invalid catalogue.");
        }
        var models = new List<ChatGptModelDto>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var model in entries.EnumerateArray())
        {
            if (ChatGptAccount.Text(model, "visibility") != "list")
            {
                continue;
            }
            var id = ChatGptAccount.Text(model, "slug");
            if (id == null || !Slug().IsMatch(id) || !seen.Add(id))
            {
                throw new InvalidOperationException("Invalid model.");
            }
            var title = ChatGptAccount.Text(model, "display_name") is { Length: > 0 and <= 120 } name
                ? name
                : id;
            models.Add(new ChatGptModelDto(id, title, Efforts(model)));
        }
        return models.ToArray();
    }

    // Execution modes such as ultra and persistent are not fixed efforts for one request.
    internal static string[] Efforts(JsonElement model)
    {
        if (
            !model.TryGetProperty("supported_reasoning_levels", out var levels)
                && !model.TryGetProperty("supported_reasoning_efforts", out levels)
            || levels.ValueKind != JsonValueKind.Array
        )
        {
            return [];
        }
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var level in levels.EnumerateArray())
        {
            var value =
                level.ValueKind == JsonValueKind.String
                    ? level.GetString()
                    : ChatGptAccount.Text(level, "effort");
            if (value != null && Fixed.Contains(value))
            {
                found.Add(value);
            }
        }
        return Fixed.Where(found.Contains).ToArray();
    }
}
