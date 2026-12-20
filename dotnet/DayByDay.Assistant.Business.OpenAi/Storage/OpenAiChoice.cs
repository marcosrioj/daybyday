namespace DayByDay.Assistant.Business.OpenAi.Storage;

// Keep a missing field distinct from a missing file. Only the latter is a fresh installation.
internal sealed record OpenAiChoice
{
    internal const string FileName = "openai.json";

    public string? Provider { get; init; }
}
