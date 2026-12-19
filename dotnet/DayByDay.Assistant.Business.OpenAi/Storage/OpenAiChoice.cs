using DayByDay.Models.Assistant.Constants;

namespace DayByDay.Assistant.Business.OpenAi.Storage;

// The connection every OpenAI request uses. Installations without this file keep the ChatGPT plan.
internal sealed record OpenAiChoice
{
    internal const string FileName = "openai.json";

    public string Provider { get; init; } = OpenAiProviders.ChatGpt;
}
