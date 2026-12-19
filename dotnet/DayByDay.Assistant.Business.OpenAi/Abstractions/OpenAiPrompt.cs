using System.Text.Json.Nodes;

namespace DayByDay.Assistant.Business.OpenAi.Abstractions;

// Instructions are constant per feature. Input carries untrusted content for one decision.
public sealed record OpenAiPrompt(string Instructions, string Input, string SchemaName, JsonObject Schema);
