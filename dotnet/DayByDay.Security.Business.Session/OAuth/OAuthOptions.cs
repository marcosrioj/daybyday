using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.OAuth;

// Where the OAuth server lives and which ways in are open. The static MCP key and OAuth work side by side by default. The
// two switches are variables the owner changes in Admin and are read every time. The origins come from the host's
// hostnames and need a restart.
public sealed class OAuthOptions(IVariables? variables = null)
{
    public const int AccessMinutes = 15;
    public const int RefreshDays = 30;
    public const int CodeSeconds = 60;
    public const int RequestMinutes = 10;
    public const int MaxClients = 100;
    public const int MaxRequests = 200;

    private readonly IVariables source = variables ?? EnvironmentVariables.Default;
    private bool? enabled;
    private bool? staticKeyEnabled;

    public bool Enabled
    {
        get => enabled ?? source.Flag(Variables.OAuth);
        init => enabled = value;
    }

    public bool StaticKeyEnabled
    {
        get => staticKeyEnabled ?? source.Flag(Variables.McpStaticKey);
        init => staticKeyEnabled = value;
    }

    // The origin that serves the metadata, the token endpoint and the MCP resource. It is also the token audience.
    public string Issuer { get; init; } = "https://localhost:7443";

    // The origin whose browser session approves a request.
    public string AuthorizeBase { get; init; } = "https://localhost:7443";

    // The owner's address from before every user had one: the bare hostname and the local path. A request that names
    // no address is served only for the owner, and a token issued for it counts only at that address.
    public string Resource => Issuer;

    // The resource, and so the token audience, of one user's address.
    public string ResourceFor(Guid user) => Issuer + McpAddress.Path(user);

    // The user an address names, or null for the legacy owner address. False when the resource is none of ours, such
    // as another host, a path that is not a canonical user ID, or a query.
    public bool TryAddress(string? resource, out Guid? user)
    {
        user = null;
        if (resource == Resource)
        {
            return true;
        }
        if (
            resource != null
            && resource.StartsWith(Issuer, StringComparison.Ordinal)
            && McpAddress.TryParse(resource[Issuer.Length..], out var named)
        )
        {
            user = named;
            return true;
        }
        return false;
    }

    public static OAuthOptions FromEnvironment(IVariables? variables = null) =>
        new(variables)
        {
            Issuer = Origin("DAY_MCP_HOSTNAME") ?? "https://localhost:7443",
            AuthorizeBase = Origin("DAY_WEB_HOSTNAME")
                ?? Origin("DAY_MCP_HOSTNAME")
                ?? "https://localhost:7443",
        };

    private static string? Origin(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } host
        && Uri.CheckHostName(host) == UriHostNameType.Dns
            ? $"https://{host.ToLowerInvariant()}"
            : null;
}
