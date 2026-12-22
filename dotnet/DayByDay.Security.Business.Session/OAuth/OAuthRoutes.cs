using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.OAuth;

public static class OAuthRoutes
{
    public const string Register = "/api/oauth/register";
    public const string Token = "/api/oauth/token";
    public const string Revoke = "/api/oauth/revoke";
    public const string Authorize = "/api/oauth/authorize";
    public const string ResourceMetadata = "/.well-known/oauth-protected-resource";
    public const string ServerMetadata = "/.well-known/oauth-authorization-server";

    // These routes carry no cookie and no owner session. A client reaches them through the connector.
    public static bool IsMachine(string? path, string method) =>
        method == "POST" && path is Register or Token or Revoke
        || method == "GET" && path is ResourceMetadata or ServerMetadata
        || method == "GET" && McpAddress.TryParseMetadata(path, out _);
}
