using System.Text.Json;
using DayByDay.Security;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DayByDay.Host;

public sealed class Boundary(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, Vault vault, Access access)
    {
        var r = context.Request;
        var response = context.Response;
        response.Headers.CacheControl = "no-store";
        response.Headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'self' wss://localhost:7443; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.XFrameOptions = "DENY";
        var ct = context.RequestAborted;
        var correlation = Guid.NewGuid();
        try
        {
            var origin = r.Headers.Origin.ToString();
            var path = r.Path.Value!;
            bool mcp = path.Equals("/api/mcp", StringComparison.Ordinal);
            bool mutate = r.Method is not ("GET" or "HEAD");
            if (!r.IsHttps || r.Host.Value != "localhost:7443" ||
                 (origin != "" || ((mutate || context.WebSockets.IsWebSocketRequest) && !mcp)) && origin != "https://localhost:7443" ||
                 r.Headers["Sec-Fetch-Site"] == "cross-site")
                throw new ApiErrorException("invalid_origin", 403);
            if (mutate && !mcp && (r.Cookies[SessionController.Anti] is not { Length: 64 } anti || !Crypto.Equal(anti, r.Headers["X-CSRF"].ToString())))
                throw new ApiErrorException("csrf", 403);
            if (context.GetEndpoint() == null || (!mutate && path == "/api/session") || path is "/api/session/setup" or "/api/session/unlock" or "/api/webauthn/options")
            {
                await next(context);
                return;
            }
            if (mcp)
            {
                await access.CheckBearer(r.Headers.Authorization.ToString(), ct);
                await Muse.Validate(r, ct);
                await access.Audit("today.read", "started", correlation, ct);
            }
            else if (path.StartsWith("/api/mcp", StringComparison.OrdinalIgnoreCase))
                throw ApiErrorException.Denied;
            var generation = vault.Authorize(r.Cookies[SessionController.Cookie], mcp);
            using var request = CancellationTokenSource.CreateLinkedTokenSource(ct, generation);
            if (path is not ("/api/session/lock" or "/api/session/change" or "/api/webauthn/configure"))
                context.RequestAborted = request.Token;
            await next(context);
            if (mcp)
                await access.Audit("today.read", "http_" + response.StatusCode, correlation, ct);
        }
        catch (Exception e)
        {
            if (response.HasStarted || ct.IsCancellationRequested)
            {
                context.Abort();
                return;
            }
            var error = e switch
            {
                ApiErrorException err => err,
                DbUpdateConcurrencyException or PostgresException { SqlState: "23505" } or DbUpdateException { InnerException: PostgresException { SqlState: "23505" } } => ApiErrorException.Conflict,
                JsonException or BadHttpRequestException => new ApiErrorException("invalid_input", 400),
                OperationCanceledException => ApiErrorException.Denied,
                _ => new ApiErrorException("unexpected", 500)
            };
            if (error.Status == 500)
                Console.Error.WriteLine($"diagnostic {correlation} {e.GetType().Name}");
            response.StatusCode = error.Status;
            await response.WriteAsJsonAsync(new
            {
                errorCode = error.Message,
                messageError = error.Message,
                data = new
                {
                    correlation
                }
            }, ct);
        }
    }
}
