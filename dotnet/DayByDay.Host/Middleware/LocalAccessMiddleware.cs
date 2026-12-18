using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Host.Mcp;
using DayByDay.Models.Security.Constants;
using DayByDay.Security;
using DayByDay.Security.Common.Persistence.Abstractions;

namespace DayByDay.Host.Middleware;

public sealed class LocalAccessMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, Vault vault, IMuseGrantStore grants,
        ISecurityAuditStore audit, RequestCorrelation correlation)
    {
        SetSecurityHeaders(context.Response);
        var request = context.Request;
        var path = request.Path.Value!;
        var mcp = path.Equals("/api/mcp", StringComparison.Ordinal);
        var mutate = request.Method is not ("GET" or "HEAD");
        ValidateOrigin(context, mcp, mutate);
        if (context.GetEndpoint() == null || (!mutate && path == "/api/session") ||
            path is "/api/session/setup" or "/api/session/unlock" or "/api/webauthn/options")
        {
            await next(context);
            return;
        }

        var ct = context.RequestAborted;
        if (mcp)
        {
            await grants.CheckBearer(request.Headers.Authorization.ToString(), ct);
            await Muse.Validate(request, ct);
            await audit.Audit("today.read", "started", correlation.Id, ct);
        }
        else if (path.StartsWith("/api/mcp", StringComparison.OrdinalIgnoreCase))
            throw ApiErrorException.Denied;

        var generation = vault.Authorize(request.Cookies[SessionCookies.Cookie], mcp);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, generation);
        if (path is not ("/api/session/lock" or "/api/session/change" or "/api/webauthn/configure"))
            context.RequestAborted = linked.Token;
        try
        {
            await next(context);
            if (mcp)
                await audit.Audit("today.read", "http_" + context.Response.StatusCode, correlation.Id, ct);
        }
        finally
        {
            context.RequestAborted = ct;
        }
    }

    private static void ValidateOrigin(HttpContext context, bool mcp, bool mutate)
    {
        var request = context.Request;
        var origin = request.Headers.Origin.ToString();
        var requireOrigin = origin != "" || ((mutate || context.WebSockets.IsWebSocketRequest) && !mcp);
        if (!request.IsHttps || request.Host.Value != "localhost:7443" ||
            (requireOrigin && origin != "https://localhost:7443") || request.Headers["Sec-Fetch-Site"] == "cross-site")
            throw new ApiErrorException("invalid_origin", StatusCodes.Status403Forbidden);
        if (mutate && !mcp && (request.Cookies[SessionCookies.Anti] is not { Length: 64 } anti ||
            !Crypto.Equal(anti, request.Headers["X-CSRF"].ToString())))
            throw new ApiErrorException("csrf", StatusCodes.Status403Forbidden);
    }

    private static void SetSecurityHeaders(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store";
        response.Headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'self' wss://localhost:7443; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.XFrameOptions = "DENY";
    }
}
