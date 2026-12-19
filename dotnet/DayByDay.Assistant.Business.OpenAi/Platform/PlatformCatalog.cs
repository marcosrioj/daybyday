using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Dtos.OpenAi;

namespace DayByDay.Assistant.Business.OpenAi.Platform;

// The Platform list names every model the key's project can call, without capabilities. Keep text models
// that accept a strict JSON schema in the Responses API, newest first. Saving a model checks it with OpenAI.
internal sealed partial class PlatformCatalog(HttpClient client)
{
    private const int MaxEntries = 2000;
    private const int MaxModels = 200;

    private static readonly string[] Excluded =
    [
        "audio",
        "realtime",
        "transcribe",
        "tts",
        "image",
        "embedding",
        "search",
        "moderation",
        "instruct",
        "whisper",
        "dall-e",
        "computer-use",
        "deep-research",
    ];

    [GeneratedRegex(@"\A[A-Za-z0-9._:-]{1,100}\z")]
    private static partial Regex Slug();

    [GeneratedRegex(@"\A(?:gpt-|chatgpt-|o\d)")]
    private static partial Regex Family();

    // Older families do not support strict structured outputs.
    [GeneratedRegex(@"\A(?:gpt-3\.5|gpt-4(?:-|\z))")]
    private static partial Regex Legacy();

    // Dated snapshots repeat their alias. The alias follows OpenAI's current release.
    [GeneratedRegex(@"-\d{4}-\d{2}-\d{2}\z")]
    private static partial Regex Snapshot();

    [GeneratedRegex(@"\A(?:o\d|gpt-(?:[5-9]|\d{2,}))")]
    private static partial Regex Reasoning();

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
        var entries = root.GetProperty("data");
        if (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() > MaxEntries)
        {
            throw new InvalidOperationException("Invalid model list.");
        }
        var found = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var model in entries.EnumerateArray())
        {
            var id = OpenAiApi.Text(model, "id");
            if (id == null || !Slug().IsMatch(id))
            {
                throw new InvalidOperationException("Invalid model.");
            }
            var created =
                model.TryGetProperty("created", out var value) && value.TryGetInt64(out var seconds)
                    ? seconds
                    : 0;
            if (Usable(id))
            {
                found[id] = Math.Max(created, found.GetValueOrDefault(id));
            }
        }
        return found
            .OrderByDescending(item => item.Value)
            .ThenBy(item => item.Key, StringComparer.Ordinal)
            .Take(MaxModels)
            .Select(item => new OpenAiModelDto(item.Key, item.Key, Efforts(item.Key)))
            .ToArray();
    }

    internal static bool Usable(string id) =>
        Family().IsMatch(id)
        && !Legacy().IsMatch(id)
        && !Snapshot().IsMatch(id)
        && !Excluded.Any(part => id.Contains(part, StringComparison.Ordinal));

    // The list has no reasoning levels. Offer the fixed levels to reasoning families and let the
    // save check reject a level the model does not accept. Chat variants answer without reasoning.
    internal static string[] Efforts(string id) =>
        Reasoning().IsMatch(id) && !id.Contains("-chat", StringComparison.Ordinal)
            ? [.. OpenAiApi.Efforts]
            : [];
}
