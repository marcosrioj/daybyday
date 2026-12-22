using System.Text.Json;

namespace DayByDay.Assistant.Business.OpenAi.Inference;

// The API base and a tolerant JSON reader for the response events.
internal static class OpenAiApi
{
    internal const string Base = "https://api.openai.com/v1";

    internal static string? Text(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object
        && parent.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
