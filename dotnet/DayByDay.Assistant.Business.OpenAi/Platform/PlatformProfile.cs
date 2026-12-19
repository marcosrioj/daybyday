namespace DayByDay.Assistant.Business.OpenAi.Platform;

// Plaintext owner-only API key and the model chosen for it. Never return the key or write it to logs.
internal sealed record PlatformProfile
{
    internal const string FileName = "platform.json";

    public string? Key { get; init; }
    public DateTimeOffset? SavedUtc { get; init; }
    public string? Model { get; init; }
    public string? Effort { get; init; }
}
