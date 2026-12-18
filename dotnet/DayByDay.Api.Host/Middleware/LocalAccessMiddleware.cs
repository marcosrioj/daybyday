using System.Security.Cryptography;
using System.Text;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;

namespace DayByDay.Api.Host.Middleware;

public sealed class LocalAccessMiddleware(RequestDelegate next, McpIngress ingress)
{
    public async Task InvokeAsync(HttpContext context)
    {
        SetSecurityHeaders(context.Response);
        var request = context.Request;
        var path = request.Path.Value!;
        var mcp = path.Equals(McpAccess.Path, StringComparison.Ordinal);
        var bearer = request.Headers.ContainsKey("Authorization");
        var activity = bearer && path == "/api/activity";
        if (!ingress.Validate(context))
        {
            ValidateOrigin(request, mcp || activity, "localhost:7443");
        }

        if (mcp)
        {
            await McpAccess.Validate(request, context.RequestAborted);
        }
        else if (request.Path.StartsWithSegments(McpAccess.Path, StringComparison.OrdinalIgnoreCase))
        {
            throw ApiErrorException.Denied;
        }
        else if (activity)
        {
            AuthorizeLocalActivity(context);
        }
        else if (bearer && request.Path.StartsWithSegments("/api"))
        {
            throw ApiErrorException.Denied;
        }

        await next(context);
    }

    private static void AuthorizeLocalActivity(HttpContext context)
    {
        var request = context.Request;
        if (
            request.Headers.ContainsKey("Cookie")
            || request.Headers.ContainsKey("Origin")
            || request.Method is not ("GET" or "POST")
        )
        {
            throw ApiErrorException.Denied;
        }

        var scopes = McpAccess.CheckBearer(request);
        var required = request.Method == "GET" ? McpScopes.ActivityRead : McpScopes.ActivityWrite;
        if (!scopes.Contains(required, StringComparer.Ordinal))
        {
            throw new ApiErrorException("insufficient_scope", StatusCodes.Status403Forbidden);
        }
    }

    private static void ValidateOrigin(HttpRequest request, bool machineRequest, string authority)
    {
        var origin = request.Headers.Origin.ToString();
        var mutate = request.Method is not ("GET" or "HEAD");
        var requireOrigin = origin.Length > 0 || mutate && !machineRequest;
        if (
            !request.IsHttps
            || request.Host.Value != authority
            || requireOrigin && origin != $"https://{authority}"
            || request.Headers["Sec-Fetch-Site"] == "cross-site" && !IsNavigation(request)
        )
        {
            throw new ApiErrorException("invalid_origin", StatusCodes.Status403Forbidden);
        }

        if (mutate && !machineRequest && !ValidCsrf(request))
        {
            throw new ApiErrorException("csrf", StatusCodes.Status403Forbidden);
        }
    }

    private static bool ValidCsrf(HttpRequest request) =>
        request.Cookies[SessionCookies.Anti] is { Length: 64 } anti
        && anti.All(char.IsAsciiHexDigit)
        && request.Headers["X-CSRF"].ToString() is { Length: 64 } header
        && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(anti),
            Encoding.UTF8.GetBytes(header)
        );

    // Google's top-level return and the clean redirect to the app both carry cross-site metadata.
    private static bool IsNavigation(HttpRequest request) =>
        HttpMethods.IsGet(request.Method)
        && request.Path.Value is "/" or SessionCookies.Callback
        && !request.Headers.ContainsKey("Origin")
        && request.Headers["Sec-Fetch-Mode"] == "navigate"
        && request.Headers["Sec-Fetch-Dest"] == "document";

    private static void SetSecurityHeaders(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store";
        response.Headers.ContentSecurityPolicy =
            "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'self'; "
            + "object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.XFrameOptions = "DENY";
    }
}
