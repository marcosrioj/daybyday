using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Dtos.OpenAi;

namespace DayByDay.Assistant.Business.OpenAi.ChatGpt;

// The plan catalogue decides which models this ChatGPT account can use. Keep the provider's order.
internal sealed partial class ChatGptCatalog(HttpClient client)
{
    private const int MaxModels = 1000;

    [GeneratedRegex(@"\A[A-Za-z0-9._:-]{1,100}\z")]
    private static partial Regex Slug();

    public async Task<OpenAiModelDto[]> List(OpenAiConnection connection, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, OpenAiApi.Base + "/models");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.Token);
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
            throw new ApiErrorException("openai_unavailable", 503);
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw OpenAiResponses.Failure(connection.Provider, response.StatusCode);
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
                throw new ApiErrorException("openai_unavailable", 503);
            }
        }
    }

    internal static OpenAiModelDto[] Parse(JsonElement root)
    {
        var entries = root.GetProperty("models");
        if (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() > MaxModels)
        {
            throw new InvalidOperationException("Invalid catalogue.");
        }
        var models = new List<OpenAiModelDto>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var model in entries.EnumerateArray())
        {
            if (OpenAiApi.Text(model, "visibility") != "list")
            {
                continue;
            }
            var id = OpenAiApi.Text(model, "slug");
            if (id == null || !Slug().IsMatch(id) || !seen.Add(id))
            {
                throw new InvalidOperationException("Invalid model.");
            }
            var title = OpenAiApi.Text(model, "display_name") is { Length: > 0 and <= 120 } name ? name : id;
            models.Add(new OpenAiModelDto(id, title, Efforts(model)));
        }
        return models.ToArray();
    }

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
                level.ValueKind == JsonValueKind.String ? level.GetString() : OpenAiApi.Text(level, "effort");
            if (value != null && OpenAiApi.Efforts.Contains(value))
            {
                found.Add(value);
            }
        }
        return OpenAiApi.Efforts.Where(found.Contains).ToArray();
    }
}
