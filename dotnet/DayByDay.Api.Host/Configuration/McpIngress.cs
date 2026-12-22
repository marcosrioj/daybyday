using System.Net;
using System.Net.Sockets;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message;
using DayByDay.Planning.Business.TaskItem;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http.Features;

namespace DayByDay.Api.Host.Configuration;

internal enum IngressRoute
{
    Browser,
    Machine,
    HttpsRedirect,
}

// Only the connector network uses this listener. Docker never publishes its port.
public sealed class McpIngress(
    string? hostname,
    string? webHostname = null,
    bool docker = false,
    int? port = null
)
{
    public string? Hostname => hostname;
    public string? WebHostname => webHostname;

    public static McpIngress Configure(WebApplicationBuilder builder)
    {
        var host = builder.Configuration["DAY_MCP_HOSTNAME"];
        var web = builder.Configuration["DAY_WEB_HOSTNAME"];
        if (string.IsNullOrEmpty(host) && string.IsNullOrEmpty(web))
        {
            return new McpIngress(null);
        }
        if (!ValidHostname(host) || !string.IsNullOrEmpty(web) && !ValidHostname(web))
        {
            throw new InvalidOperationException("Use fully qualified tunnel hostnames.");
        }
        var local = builder.Configuration["urls"];
        var address = local switch
        {
            "https://+:8443" => "+",
            "https://127.0.0.1:7443" => "127.0.0.1",
            _ => throw new InvalidOperationException("Unexpected local HTTPS binding for MCP."),
        };
        var port = builder.Configuration["DAY_MCP_PORT"] ?? "8081";
        if (port is not ("8081" or "8082"))
        {
            throw new InvalidOperationException("Unsupported private MCP port.");
        }
        builder.WebHost.UseUrls(local, $"http://{address}:{port}");
        return new McpIngress(
            host!.ToLowerInvariant(),
            string.IsNullOrEmpty(web) ? null : web.ToLowerInvariant(),
            address == "+",
            int.Parse(port)
        );
    }

    private static bool ValidHostname(string? value) =>
        value is { Length: <= 253 }
        && value.Contains('.')
        && Uri.CheckHostName(value) == UriHostNameType.Dns
        && value
            .Split('.')
            .All(part =>
                part.Length is > 0 and <= 63
                && part[0] != '-'
                && part[^1] != '-'
                && part.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            );

    public static bool IsConnector(HttpContext context) => context.Connection.LocalPort is 8081 or 8082;

    // The public MCP addresses all reach the one endpoint. POST /{userId} is the address of that user, on the connector
    // and on the local listener alike. POST / is the owner's address from before every user had one, and only the
    // connector carries it. The raw request line must match exactly, so an encoded, upper-case or otherwise spelled
    // variant is no address. The user is stored on the request, and the credential must belong to that user.
    public static Task RouteConnector(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        if (request.Method == "POST")
        {
            var raw = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
            if (IsConnector(context) && raw == "/" && request.Path == "/")
            {
                request.Path = McpAccess.Path;
            }
            else if (raw == request.Path.Value && McpAddress.TryParse(raw, out var user))
            {
                context.Items[McpAddress.ItemKey] = user;
                request.Path = McpAccess.Path;
            }
        }
        return next(context);
    }

    internal bool MachineTarget(HttpContext context)
    {
        var request = context.Request;
        var raw = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
        var post = request.Method == "POST";
        return hostname != null
            && !request.QueryString.HasValue
            && string.Equals(request.Host.Value, hostname, StringComparison.OrdinalIgnoreCase)
            && (
                // OAuth metadata, registration, tokens and revocation. None of them takes a cookie.
                OAuthRoutes.IsMachine(request.Path.Value, request.Method)
                    && raw == request.Path.Value
                || post && raw is "/"
                || post && McpAddress.TryParse(raw, out _) && request.Path.Value == McpAccess.Path
                || post && raw == McpAccess.Path && request.Path.Value == McpAccess.Path
                || post && raw == MailPush.Path && request.Path.Value == MailPush.Path
                || post && raw == SyncPush.Path && request.Path.Value == SyncPush.Path
            );
    }

    internal async ValueTask<IngressRoute> Validate(HttpContext context)
    {
        var request = context.Request;
        var headers = request.Headers;
        if (!IsConnector(context))
        {
            if (
                !request.IsHttps
                || request.Host.Value != "localhost:7443"
                || headers.ContainsKey("Forwarded")
                || headers.Keys.Any(key =>
                    key.StartsWith("CF-", StringComparison.OrdinalIgnoreCase)
                    || key.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                throw InvalidOrigin();
            }
            return IngressRoute.Browser;
        }

        // An HTTP visit may only reach a fixed redirect after the browser host and peer checks.
        var scheme = headers["X-Forwarded-Proto"].ToString();
        var redirect =
            scheme == "http"
            && request.Method is "GET" or "HEAD"
            && request.Path.Value == "/"
            && context.Features.Get<IHttpRequestFeature>()?.RawTarget?.Split('?', 2)[0] == "/";
        if (
            port != null && port != context.Connection.LocalPort
            || scheme != "https" && !redirect
            || !IPAddress.TryParse(headers["CF-Connecting-IP"].ToString(), out _)
        )
        {
            throw InvalidOrigin();
        }
        if (MachineTarget(context))
        {
            var origin = headers.Origin.ToString();
            if (
                context.GetEndpoint() == null
                || headers.ContainsKey("Cookie")
                || headers["Sec-Fetch-Site"] == "cross-site"
                || origin.Length != 0 && origin != $"https://{hostname}"
            )
            {
                throw InvalidOrigin();
            }
            return IngressRoute.Machine;
        }

        if (
            webHostname == null
            || !string.Equals(request.Host.Value, webHostname, StringComparison.OrdinalIgnoreCase)
            || headers.ContainsKey("Forwarded")
            || headers.ContainsKey("X-Forwarded-Host")
            || headers.ContainsKey("Authorization")
            || request.Path.StartsWithSegments(McpAccess.Path)
            || request.Path.StartsWithSegments(MailPush.Path)
            || request.Path.StartsWithSegments(SyncPush.Path)
            || !await TrustedConnector(context)
        )
        {
            throw InvalidOrigin();
        }
        if (redirect)
        {
            return IngressRoute.HttpsRedirect;
        }
        request.Host = new HostString(webHostname);
        request.Scheme = "https";
        return IngressRoute.Browser;
    }

    // The address a public OAuth request counts against. Behind the tunnel it is the one the connector reports in
    // CF-Connecting-IP, and only when the peer is the trusted connector: Cloudflare sets that header at its edge and
    // the connector's private listener is the only way to reach it. In every other case, including a header from a
    // peer that is not the connector, the address of the connection is used and the header is ignored, so a caller
    // can never choose the address it is counted under. An IPv6 address counts as its /64, because one subscriber
    // holds a whole /64 and could otherwise rotate through addresses.
    internal async ValueTask<string> ClientAddress(HttpContext context)
    {
        if (
            IsConnector(context)
            && await TrustedConnector(context)
            && IPAddress.TryParse(context.Request.Headers["CF-Connecting-IP"].ToString(), out var reported)
        )
        {
            return Normalize(reported);
        }
        return context.Connection.RemoteIpAddress is { } peer ? Normalize(peer) : "unknown";
    }

    private static string Normalize(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }
        Span<byte> bytes = stackalloc byte[16];
        address.TryWriteBytes(bytes, out _);
        bytes[8..].Clear();
        return new IPAddress(bytes).ToString() + "/64";
    }

    private async ValueTask<bool> TrustedConnector(HttpContext context)
    {
        if (context.Connection.RemoteIpAddress is not { } peer)
        {
            return false;
        }
        if (!docker)
        {
            return IPAddress.IsLoopback(peer);
        }
        try
        {
            // Resolve the Compose service on the private bridge. Its IP may change on restart.
            var addresses = await Dns.GetHostAddressesAsync("tunnel", context.RequestAborted);
            return addresses.Any(ip => ip.MapToIPv6().Equals(peer.MapToIPv6()));
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static ApiErrorException InvalidOrigin() => new("invalid_origin", 403);
}
