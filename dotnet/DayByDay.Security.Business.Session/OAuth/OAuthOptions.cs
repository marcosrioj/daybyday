using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.OAuth;

// Where the OAuth server lives and whether assistants may connect. The switch is a variable an admin changes and is read
// every time. The origins come from the host's hostnames and need a restart.
public sealed class OAuthOptions(IVariables? variables = null)
{
    public const int AccessMinutes = 15;
    public const int RefreshDays = 30;
    public const int CodeSeconds = 60;
    public const int RequestMinutes = 10;

    // Clients that registered and that nobody has approved yet. Approved ones are never counted.
    public const int MaxPendingClients = 1000;

    // Consent pages open at the same time, over all users.
    public const int MaxRequests = 5000;

    private readonly IVariables source = variables ?? EnvironmentVariables.Default;
    private readonly bool? enabled;

    public bool Enabled
    {
        get => enabled ?? source.Flag(Variables.OAuth);
        init => enabled = value;
    }

    // The origin that serves the metadata, the token endpoint and every MCP address.
    public string Issuer { get; init; } = "https://localhost:7443";

    // The origin whose browser session approves a request.
    public string AuthorizeBase { get; init; } = "https://localhost:7443";

    // The resource, and so the token audience, of one user's address.
    public string ResourceFor(Guid user) => Issuer + McpAddress.Path(user);

    // The user an address names. False when the resource is none of ours, such as another host, a path that is not a
    // canonical user ID, or a query.
    public bool TryAddress(string? resource, out Guid user)
    {
        user = Guid.Empty;
        return resource != null
            && resource.StartsWith(Issuer, StringComparison.Ordinal)
            && McpAddress.TryParse(resource[Issuer.Length..], out user);
    }

    // Whether the user may answer a request made for this resource. Only the user an address belongs to can. A request
    // that named no address is for whoever answers it.
    public bool Belongs(string? resource, Guid user) =>
        resource == null || TryAddress(resource, out var named) && named == user;

    public static OAuthOptions FromEnvironment(IVariables? variables = null) =>
        new(variables)
        {
            Issuer = Origin("ENV_MCP_HOSTNAME") ?? "https://localhost:7443",
            AuthorizeBase = Origin("ENV_WEB_HOSTNAME")
                ?? Origin("ENV_MCP_HOSTNAME")
                ?? "https://localhost:7443",
        };

    private static string? Origin(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } host
        && Uri.CheckHostName(host) == UriHostNameType.Dns
            ? $"https://{host.ToLowerInvariant()}"
            : null;
}
