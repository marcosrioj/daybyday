using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message;
using DayByDay.Models.Security.Constants;
using DayByDay.Planning.Business.TaskItem;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http.Features;

namespace DayByDay.Api.Host.Middleware;

public sealed class LocalAccessMiddleware(RequestDelegate next, McpIngress ingress)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var path = request.Path.Value!;
        var mcp = path.Equals(McpAccess.Path, StringComparison.Ordinal);
        var machineApi =
            request.Headers.ContainsKey("Authorization") && request.Path.StartsWithSegments("/api");
        var route = await ingress.Validate(context);
        if (route == IngressRoute.HttpsRedirect)
        {
            context.Response.Redirect($"https://{ingress.WebHostname}/", permanent: true);
            return;
        }
        var connector = route == IngressRoute.Machine;
        if (!connector)
        {
            if (
                request.Headers.ContainsKey("Origin")
                    && request.Headers.Origin.ToString() != $"https://{request.Host.Value}"
                || request.Headers["Sec-Fetch-Site"] == "cross-site" && !IsNavigation(request)
            )
            {
                throw new ApiErrorException("invalid_origin", 403);
            }
        }

        // MVC otherwise accepts case, escaping and trailing-slash variants of the redirect URI.
        if (
            request.Path.StartsWithSegments(SessionCookies.Callback)
            && (
                path != SessionCookies.Callback
                || context.Features.Get<IHttpRequestFeature>()?.RawTarget?.Split('?', 2)[0]
                    != SessionCookies.Callback
            )
        )
        {
            throw new ApiErrorException("invalid_origin", 403);
        }

        var syncPush = request.Path.StartsWithSegments(SyncPush.Path, StringComparison.OrdinalIgnoreCase);
        if (OAuthRoutes.IsMachine(path, request.Method))
        {
            // Client registration, tokens and metadata have no session. A cookie or a key here is a mistake or an attack.
            if (request.Headers.ContainsKey("Cookie") || request.Headers.ContainsKey("Authorization"))
            {
                throw ApiErrorException.Denied;
            }
        }
        else if (
            syncPush || request.Path.StartsWithSegments(MailPush.Path, StringComparison.OrdinalIgnoreCase)
        )
        {
            // Pub/Sub and Google Calendar reach these routes only through the connector. The feature verifies the
            // OIDC token or the channel secret.
            if (!connector || path != (syncPush ? SyncPush.Path : MailPush.Path))
            {
                throw ApiErrorException.Denied;
            }
        }
        else if (connector && !mcp)
        {
            throw ApiErrorException.Denied;
        }
        else if (mcp)
        {
            // Validate puts the connection's user on the request.
            await McpAccess.Validate(request, context.RequestAborted);
        }
        else if (request.Path.StartsWithSegments(McpAccess.Path, StringComparison.OrdinalIgnoreCase))
        {
            throw ApiErrorException.Denied;
        }
        else if (machineApi)
        {
            AuthorizeLocalApi(request, LocalApiScope(path, request.Method));
            context.User = McpAccess.Acting("LocalScript", OwnerUser.OwnerId);
        }

        await next(context);
    }

    // Only these local REST operations may use a machine credential instead of browser CSRF.
    private static string LocalApiScope(string path, string method)
    {
        const string questions = "/api/questions";
        var item = IsRecord(questions + "/") || IsRecord(questions + "/tags/");
        bool IsRecord(string prefix) =>
            path.StartsWith(prefix, StringComparison.Ordinal)
            && Guid.TryParseExact(path.AsSpan(prefix.Length), "D", out _);
        return (path, method) switch
        {
            ("/api/activity", "GET") => McpScopes.ActivityRead,
            ("/api/activity", "POST") => McpScopes.ActivityWrite,
            (questions or "/api/questions/tags", "GET") => McpScopes.KnowledgeRead,
            (questions, "POST") => McpScopes.KnowledgeWrite,
            (_, "GET") when item => McpScopes.KnowledgeRead,
            (_, "PUT" or "DELETE") when item => McpScopes.KnowledgeWrite,
            ("/api/mail/messages", "POST") => McpScopes.MailSend,
            _ => throw ApiErrorException.Denied,
        };
    }

    private static void AuthorizeLocalApi(HttpRequest request, string required)
    {
        if (request.Headers.ContainsKey("Cookie") || request.Headers.ContainsKey("Origin"))
        {
            throw ApiErrorException.Denied;
        }
        var scopes = McpAccess.CheckBearer(request);
        if (!scopes.Contains(required, StringComparer.Ordinal))
        {
            throw new ApiErrorException("insufficient_scope", StatusCodes.Status403Forbidden);
        }
    }

    // A member reaches Knowledge, local Planning, their own activity and their own assistant connections. Everything
    // else belongs to the installation's owner: Google, Mail, OpenAI, backups, MCP keys, sync and user management.
    // The gate lists what a member may use, so a new route is owner-only until someone decides otherwise.
    public static Task CheckMember(HttpContext context, RequestDelegate next)
    {
        var user = context.User;
        if (
            user.Identity?.IsAuthenticated == true
            && Guid.TryParse(user.FindFirstValue(RequestUser.Claim), out var id)
            && !UserRoles.IsOwner(id)
            && !MemberAllows(context.Request.Path, context.Request.Method)
        )
        {
            throw new ApiErrorException("owner_only", StatusCodes.Status403Forbidden);
        }
        return next(context);
    }

    internal static bool MemberAllows(PathString path, string method)
    {
        if (path.StartsWithSegments("/api/session", StringComparison.OrdinalIgnoreCase))
        {
            // Reading the session, signing out, signing in again and connecting or disconnecting the member's own
            // Calendar and Tasks are fine. The Google client and its setup are the owner's.
            return method is "GET" or "HEAD"
                || path.Value is "/api/session/logout" or "/api/session/login" or "/api/session/google";
        }
        if (path.StartsWithSegments("/api/mail", StringComparison.OrdinalIgnoreCase))
        {
            // A member uses Gmail through their own grant and their own triage settings. The push endpoint is
            // anonymous and never reaches this check.
            return path.Value
                is "/api/mail"
                    or "/api/mail/notifications"
                    or "/api/mail/notifications/read"
                    or "/api/mail/messages"
                    or "/api/mail/settings"
                    or "/api/mail/watch";
        }
        if (path.StartsWithSegments("/api/account", StringComparison.OrdinalIgnoreCase))
        {
            // A member removes their own account. Nothing else lives under this path.
            return path.Value == "/api/account/removal" && method == "POST";
        }
        if (path.StartsWithSegments("/api/backups", StringComparison.OrdinalIgnoreCase))
        {
            // A member's archives hold only their own data and live in their own folder.
            return true;
        }
        if (path.StartsWithSegments("/api/openai", StringComparison.OrdinalIgnoreCase))
        {
            // A member brings their own OpenAI Platform key. Signing in with the owner's ChatGPT plan is the owner's.
            return !path.StartsWithSegments("/api/openai/chatgpt", StringComparison.OrdinalIgnoreCase);
        }
        if (path.StartsWithSegments("/api/mcp-access", StringComparison.OrdinalIgnoreCase))
        {
            // A member reads their own MCP address. The static key and its scopes are the owner's.
            return method is "GET" or "HEAD" && path.Value == "/api/mcp-access";
        }
        return path.StartsWithSegments("/api/questions", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/planning", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/activity", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/oauth", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments(McpAccess.Path, StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/api/openapi", StringComparison.OrdinalIgnoreCase);
    }

    // Run after fallback authorization so an expired session gets a JSON 401 even on a write.
    public static Task CheckBrowserWrite(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        if (
            request.Method is not ("GET" or "HEAD")
            && context.User.Identity?.AuthenticationType is not ("Mcp" or "LocalScript")
            && request.Path.Value != MailPush.Path
            && request.Path.Value != SyncPush.Path
            // A client without a cookie has no ambient authority for a forged request to use.
            && !(
                OAuthRoutes.IsMachine(request.Path.Value, request.Method)
                && !request.Headers.ContainsKey("Cookie")
            )
        )
        {
            if (request.Headers.Origin.ToString() != $"https://{request.Host.Value}")
            {
                throw new ApiErrorException("invalid_origin", 403);
            }
            if (!ValidCsrf(request))
            {
                throw new ApiErrorException("csrf", 403);
            }
        }
        return next(context);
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
        && request.Path.Value is "/" or SessionCookies.Callback or OAuthRoutes.Authorize
        && !request.Headers.ContainsKey("Origin")
        && request.Headers["Sec-Fetch-Mode"] == "navigate"
        && request.Headers["Sec-Fetch-Dest"] == "document";

    public static Task SetSecurityHeaders(HttpContext context, RequestDelegate next)
    {
        var response = context.Response;
        response.Headers.CacheControl = "no-store";
        response.Headers["Cloudflare-CDN-Cache-Control"] = "no-store";
        response.Headers["CDN-Cache-Control"] = "no-store";
        response.Headers.ContentSecurityPolicy =
            "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'self'; "
            + "object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.XFrameOptions = "DENY";
        return next(context);
    }
}
