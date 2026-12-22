namespace DayByDay.Security.Common.Domain;

// The MCP address of one user: the MCP hostname, a slash and the user's ID in its canonical form, for example
// https://mcp.example.com/00000000-0000-4000-8000-0000000d4b01. The ID says whose connection the address is. It is not
// a credential: a key or token must also belong to that user, so guessing or sharing an address grants nothing.
// Only the canonical lower-case form is an address, so spelling variants never reach a route.
public static class McpAddress
{
    // The request item that holds the user an address names, put there by the connector routing.
    public const string ItemKey = "DayByDay.McpAddressUser";

    // RFC 9728 protected resource metadata for an address is served under this prefix plus the same ID.
    public const string MetadataPrefix = "/.well-known/oauth-protected-resource/";

    public static string Path(Guid user) => "/" + user.ToString("D");

    // The address to give an assistant, or null while no tunnel hostname is configured.
    public static string? Remote(string? hostname, Guid user) =>
        hostname != null && Uri.CheckHostName(hostname) == UriHostNameType.Dns && hostname.Contains('.')
            ? $"https://{hostname.ToLowerInvariant()}{Path(user)}"
            : null;

    public static string MetadataPath(Guid user) => MetadataPrefix + user.ToString("D");

    public static bool TryParse(string? path, out Guid user)
    {
        user = Guid.Empty;
        return path is { Length: 37 } && path[0] == '/' && Canonical(path[1..], out user);
    }

    public static bool TryParseMetadata(string? path, out Guid user)
    {
        user = Guid.Empty;
        return path != null
            && path.StartsWith(MetadataPrefix, StringComparison.Ordinal)
            && Canonical(path[MetadataPrefix.Length..], out user);
    }

    public static bool Canonical(string? value, out Guid user)
    {
        user = Guid.Empty;
        return value is { Length: 36 }
            && Guid.TryParseExact(value, "D", out user)
            && string.Equals(user.ToString("D"), value, StringComparison.Ordinal);
    }
}
