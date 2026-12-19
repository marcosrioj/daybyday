namespace DayByDay.Assistant.Business.OpenAi.ChatGpt;

// Plaintext owner-only plan state. Never return tokens to the browser or write them to logs.
internal sealed record ChatGptProfile
{
    internal const string FileName = "chatgpt.json";

    public required Guid HostId { get; init; }
    public string? ClientId { get; init; }
    public string? Subject { get; init; }
    public string? Email { get; init; }
    public string[] Scopes { get; init; } = [];
    public string? AccessToken { get; init; }
    public DateTimeOffset? AccessExpiresUtc { get; init; }
    public string? RefreshToken { get; init; }
    public DateTimeOffset? RefreshExpiresUtc { get; init; }
    public DateTimeOffset? EarliestRefreshUtc { get; init; }
    public string? Model { get; init; }
    public string? Effort { get; init; }

    public bool Connected(DateTimeOffset now) =>
        Subject != null && RefreshToken != null && RefreshExpiresUtc > now;

    public bool PlanEnabled =>
        Scopes.Contains(ChatGptAccount.PlanScope, StringComparer.Ordinal)
        && Scopes.Contains("resource.invoke", StringComparer.Ordinal);

    public ChatGptProfile WithoutTokens() =>
        this with
        {
            Scopes = [],
            AccessToken = null,
            AccessExpiresUtc = null,
            RefreshToken = null,
            RefreshExpiresUtc = null,
            EarliestRefreshUtc = null,
        };
}
