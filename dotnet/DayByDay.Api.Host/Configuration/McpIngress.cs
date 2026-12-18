using System.Net;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Microsoft.AspNetCore.Http.Features;

namespace DayByDay.Api.Host.Configuration;

// Only the connector network uses this listener. Docker never publishes its port.
public sealed class McpIngress(string? hostname)
{
    private const int Port = 8081;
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
        builder.WebHost.UseUrls(local, $"http://{address}:{Port}", $"http://{address}:{AccessIngress.Port}");
        return new McpIngress(host);
    }

    public static bool IsConnector(HttpContext context) => context.Connection.LocalPort == Port;

    public bool Validate(HttpContext context)
    {
        var request = context.Request;
        var headers = request.Headers;
        if (!IsConnector(context))
        {
            // A misrouted tunnel must not turn the local UI into a public origin.
            if (
                headers.ContainsKey("CF-Connecting-IP")
                || headers.ContainsKey("CF-Ray")
                || headers.ContainsKey("Forwarded")
                || headers.Keys.Any(key => key.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase))
            )
            {
                throw new ApiErrorException("invalid_origin", 403);
            }

            return false;
        }

        // Check the original target before any static files, session exemptions or routing fallbacks.
        var origin = headers.Origin.ToString();
        if (
            hostname == null
            || request.Method != "POST"
            || context.Features.Get<IHttpRequestFeature>()?.RawTarget != McpAccess.Path
            || request.Path != McpAccess.Path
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
