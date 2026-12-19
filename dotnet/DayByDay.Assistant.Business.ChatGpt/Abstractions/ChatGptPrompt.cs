using System.Text.Json.Nodes;

namespace DayByDay.Assistant.Business.ChatGpt.Abstractions;

// Instructions are constant per feature. Input carries untrusted content for one decision.
public sealed record ChatGptPrompt(string Instructions, string Input, string SchemaName, JsonObject Schema);
