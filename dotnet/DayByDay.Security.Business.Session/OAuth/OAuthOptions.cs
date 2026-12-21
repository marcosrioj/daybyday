namespace DayByDay.Security.Business.Session.OAuth;

// Where the OAuth server lives and which ways in are open. The static MCP key and OAuth work side by side by default.
public sealed class OAuthOptions
{
    public const int AccessMinutes = 15;
    public const int RefreshDays = 30;
    public const int CodeSeconds = 60;
    public const int RequestMinutes = 10;
    public const int MaxClients = 100;
    public const int MaxRequests = 200;

    public bool Enabled { get; init; } = true;
    public bool StaticKeyEnabled { get; init; } = true;

    // The origin that serves the metadata, the token endpoint and the MCP resource. It is also the token audience.
    public string Issuer { get; init; } = "https://localhost:7443";

    // The origin whose browser session approves a request.
    public string AuthorizeBase { get; init; } = "https://localhost:7443";

    public string Resource => Issuer;

    public static OAuthOptions FromEnvironment() =>
        new()
        {
            Enabled = !Off("DAY_OAUTH"),
            StaticKeyEnabled = !Off("DAY_MCP_STATIC_KEY"),
            Issuer = Origin("DAY_MCP_HOSTNAME") ?? "https://localhost:7443",
            AuthorizeBase = Origin("DAY_WEB_HOSTNAME")
                ?? Origin("DAY_MCP_HOSTNAME")
                ?? "https://localhost:7443",
        };

    private static bool Off(string name) =>
        Environment.GetEnvironmentVariable(name) is "0" or "false" or "False";

    private static string? Origin(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } host
        && Uri.CheckHostName(host) == UriHostNameType.Dns
            ? $"https://{host.ToLowerInvariant()}"
            : null;
}
