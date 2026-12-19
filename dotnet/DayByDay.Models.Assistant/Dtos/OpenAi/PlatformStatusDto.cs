namespace DayByDay.Models.Assistant.Dtos.OpenAi;

// KeyHint holds the last four characters of the saved key. The key itself never leaves the host.
public sealed record PlatformStatusDto(
    bool Connected,
    string? KeyHint,
    string? Model,
    string? Effort,
    DateTimeOffset? SavedUtc
);
