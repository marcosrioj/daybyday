using System.Net;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message;
using Microsoft.AspNetCore.Http.Features;

namespace DayByDay.Api.Host.Configuration;

// Only the connector network uses this listener. Docker never publishes its port.
public sealed class McpIngress(string? hostname)
{
    public string? Hostname => hostname;

    public static McpIngress Configure(WebApplicationBuilder builder)
    {
        var host = builder.Configuration["DAY_MCP_HOSTNAME"];
        if (string.IsNullOrEmpty(host))
        {
            return new McpIngress(null);
        }

        if (Uri.CheckHostName(host) != UriHostNameType.Dns || !host.Contains('.') || host.EndsWith('.'))
        {
            throw new InvalidOperationException("Use a fully qualified MCP hostname.");
        }

        var local = builder.Configuration["urls"];
        // Native tests bind both listeners to loopback. Containers use a private bridge.
        var address = local switch
        {
            "https://+:8443" => "+",
            "https://127.0.0.1:7443" => "127.0.0.1",
            _ => throw new InvalidOperationException("Unexpected local HTTPS binding for MCP."),
        };
        // Some existing Docker routes still target the previous web port. Bind exactly
        // one origin and restrict both choices to MCP and authenticated Gmail pushes.
        var port = builder.Configuration["DAY_MCP_PORT"] ?? "8081";
        if (port is not ("8081" or "8082"))
        {
            throw new InvalidOperationException("Unsupported private MCP port.");
        }
        builder.WebHost.UseUrls(local, $"http://{address}:{port}");
        return new McpIngress(host);
    }

    public static bool IsConnector(HttpContext context) => context.Connection.LocalPort is 8081 or 8082;

    // The dedicated tunnel forwards the public hostname with an empty Path filter.
    // Translate only the exact root POST on the private listener before ASP.NET picks a route.
    public static Task RouteConnector(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        if (
            IsConnector(context)
            && request.Method == "POST"
            && request.Path == "/"
            && context.Features.Get<IHttpRequestFeature>()?.RawTarget == "/"
        )
        {
            request.Path = McpAccess.Path;
        }
        return next(context);
    }

    public bool Validate(HttpContext context)
    {
        var request = context.Request;
        var headers = request.Headers;
        if (!IsConnector(context))
        {
            // A misrouted tunnel must not turn the local UI into a public origin.
            if (
                headers.ContainsKey("Forwarded")
                || headers.Keys.Any(key => key.StartsWith("CF-", StringComparison.OrdinalIgnoreCase))
                || headers.Keys.Any(key => key.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase))
            )
            {
                throw new ApiErrorException("invalid_origin", 403);
            }

            return false;
        }

        // Check the original target before any static files, session exemptions or routing fallbacks.
        // Only MCP and the Gmail Pub/Sub push target are public. Each has exactly one raw form.
        var origin = headers.Origin.ToString();
        var raw = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
        if (
            hostname == null
            || request.Method != "POST"
            || !(
                raw is "/" or McpAccess.Path && request.Path == McpAccess.Path
                || raw == MailPush.Path && request.Path == MailPush.Path
            )
            || request.QueryString.HasValue
            || context.GetEndpoint() == null
            || !string.Equals(request.Host.Value, hostname, StringComparison.OrdinalIgnoreCase)
            || headers["X-Forwarded-Proto"].ToString() != "https"
            || !IPAddress.TryParse(headers["CF-Connecting-IP"].ToString(), out _)
            || headers.ContainsKey("Cookie")
            || headers["Sec-Fetch-Site"] == "cross-site"
            || (origin.Length != 0 && origin != $"https://{hostname}")
        )
        {
            throw new ApiErrorException("invalid_origin", 403);
        }

        return true;
    }
}
