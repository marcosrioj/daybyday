using System.Text.Json;

namespace DayByDay.Assistant.Business.OpenAi.Inference;

// Shared by both connections: the API base, the fixed reasoning levels and a tolerant JSON reader.
internal static class OpenAiApi
{
    internal const string Base = "https://api.openai.com/v1";

    // Execution modes such as ultra and persistent are not fixed efforts for one request.
    internal static readonly string[] Efforts = ["none", "minimal", "low", "medium", "high", "xhigh", "max"];

    internal static string? Text(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object
        && parent.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
