using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Abstractions;

namespace DayByDay.Api.Host.Middleware;

public sealed class LocalAccessMiddleware(RequestDelegate next, McpIngress ingress)
{
    public async Task InvokeAsync(
        HttpContext context,
        Vault vault,
        IMcpGrantStore grants,
        ISecurityAuditStore audit,
        AccessIngress access,
        RequestCorrelation correlation
    )
    {
        SetSecurityHeaders(context.Response);
        var request = context.Request;
        var path = request.Path.Value!;
        var mcp = path.Equals(McpAccess.Path, StringComparison.Ordinal);
        var mutate = request.Method is not ("GET" or "HEAD");
        if (context.Connection.LocalPort == AccessIngress.Port)
        {
            var host = await access.Authorize(context);
            request.Scheme = "https";
            SetSecurityHeaders(context.Response, host);
            ValidateOrigin(context, false, mutate, host);
        }
        else if (!ingress.Validate(context))
        {
            ValidateOrigin(context, mcp, mutate);
        }

        if (
            context.GetEndpoint() == null
            || (!mutate && path == "/api/session")
            || path is "/api/session/setup" or "/api/session/unlock" or "/api/webauthn/options"
        )
        {
            await next(context);
            return;
        }

        var ct = context.RequestAborted;
        string? action = null;
        if (mcp)
        {
            var grant = await grants.CheckBearer(request.Headers.Authorization.ToString(), ct);
            action = await McpAccess.Validate(request, grant, ct);
            await audit.Audit(action, "started", correlation.Id, ct);
        }
        else if (request.Path.StartsWithSegments(McpAccess.Path, StringComparison.OrdinalIgnoreCase))
        {
            throw ApiErrorException.Denied;
        }

        var generation = vault.Authorize(request.Cookies[SessionCookies.Cookie], mcp);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, generation);
        if (path is not ("/api/session/lock" or "/api/session/change" or "/api/webauthn/configure"))
        {
            context.RequestAborted = linked.Token;
        }

        try
        {
            await next(context);
            if (action != null)
            {
                await audit.Audit(action, "http_" + context.Response.StatusCode, correlation.Id, ct);
            }
        }
        finally
        {
            context.RequestAborted = ct;
        }
    }

    private static void ValidateOrigin(HttpContext context, bool mcp, bool mutate, string? publicHost = null)
    {
        var request = context.Request;
        var origin = request.Headers.Origin.ToString();
        var requireOrigin = origin != "" || ((mutate || context.WebSockets.IsWebSocketRequest) && !mcp);
        var authority = publicHost ?? "localhost:7443";
        var externalNavigation =
            publicHost != null
                ? HttpMethods.IsGet(request.Method)
                    && request.Path == "/"
                    && request.Headers["Sec-Fetch-Mode"] == "navigate"
                : IsGoogleReturn(request);
        if (
            !request.IsHttps
            || request.Host.Value != authority
            || (requireOrigin && origin != $"https://{authority}")
            || (request.Headers["Sec-Fetch-Site"] == "cross-site" && !externalNavigation)
        )
        {
            throw new ApiErrorException("invalid_origin", StatusCodes.Status403Forbidden);
        }

        if (
            mutate
            && !mcp
            && (
                request.Cookies[SessionCookies.Anti] is not { Length: 64 } anti
                || !Crypto.Equal(anti, request.Headers["X-CSRF"].ToString())
            )
        )
        {
            throw new ApiErrorException("csrf", StatusCodes.Status403Forbidden);
        }
    }

    // This exception serves a static document only. The code exchange still requires
    // the original unlocked session, anti-forgery token, PKCE verifier and one-use state.
    private static bool IsGoogleReturn(HttpRequest request) =>
        HttpMethods.IsGet(request.Method)
        && request.Path == "/"
        && !request.Headers.ContainsKey("Origin")
        && request.Headers["Sec-Fetch-Mode"] == "navigate"
        && request.Headers["Sec-Fetch-Dest"] == "document"
        && request.Query["state"].Count == 1
        && (request.Query["code"].Count == 1 ^ request.Query["error"].Count == 1);

    private static void SetSecurityHeaders(HttpResponse response, string authority = "localhost:7443")
    {
        response.Headers.CacheControl = "no-store";
        response.Headers.ContentSecurityPolicy =
            "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; "
            + $"connect-src 'self' wss://{authority}; "
            + "object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.XFrameOptions = "DENY";
    }
}
