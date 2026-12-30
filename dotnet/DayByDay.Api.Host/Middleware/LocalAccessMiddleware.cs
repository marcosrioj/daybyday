using System.Security.Cryptography;
using System.Text;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email;
using DayByDay.Messages.Business.Conversation.Sms;
using DayByDay.Models.Security.Constants;
using DayByDay.Planning.Business.TaskItem;
using DayByDay.Security.Business.Session.Controllers;
using DayByDay.Security.Business.Session.OAuth;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Net.Http.Headers;

namespace DayByDay.Api.Host.Middleware;

public sealed class LocalAccessMiddleware(RequestDelegate next, McpIngress ingress)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var path = request.Path.Value!;
        var mcp = path.Equals(McpAccess.Path, StringComparison.Ordinal);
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
            context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>()
                is { ActionName: nameof(SessionController.Callback) }
            && !IsCallback(request)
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
            syncPush || request.Path.StartsWithSegments(EmailPush.Path, StringComparison.OrdinalIgnoreCase)
        )
        {
            // A provider's notifications reach these routes only through the connector. The feature verifies the
            // OIDC token or the channel secret.
            if (!connector || path != (syncPush ? SyncPush.Path : EmailPush.Path))
            {
                throw ApiErrorException.Denied;
            }
        }
        else if (SmsWebhook.IsNear(path))
        {
            // The provider of text messages reports here, through the connector only, with a plain form. The feature
            // verifies its signature over the public address and every field.
            if (!connector || !SmsWebhook.Matches(path) || !IsPlainForm(request))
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
        else if (request.Headers.ContainsKey("Authorization"))
        {
            // The browser signs in with its cookie. A token opens nothing but an MCP address.
            throw ApiErrorException.Denied;
        }

        await next(context);
    }

    // Run after fallback authorization so an expired session gets a JSON 401 even on a write.
    public static Task CheckBrowserWrite(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        if (
            request.Method is not ("GET" or "HEAD")
            && context.User.Identity?.AuthenticationType != "Mcp"
            && request.Path.Value != EmailPush.Path
            && request.Path.Value != SyncPush.Path
            && !SmsWebhook.Matches(request.Path.Value)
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

    private static bool IsPlainForm(HttpRequest request) =>
        MediaTypeHeaderValue.TryParse(request.ContentType, out var type)
        && type.MediaType.Equals("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
        && !request.Headers.ContainsKey("Content-Encoding")
        && !request.Headers.ContainsKey("Authorization")
        && !request.Headers.ContainsKey("Cookie");

    private static bool ValidCsrf(HttpRequest request) =>
        request.Cookies[SessionCookies.Anti] is { Length: 64 } anti
        && anti.All(char.IsAsciiHexDigit)
        && request.Headers["X-CSRF"].ToString() is { Length: 64 } header
        && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(anti),
            Encoding.UTF8.GetBytes(header)
        );

    // Exactly the address registered with the provider's client.
    private static bool IsCallback(HttpRequest request) =>
        request.Path.Value is { } path
        && path.Split('/') is ["", "api", "session", { Length: > 0 and <= 16 } provider, "callback"]
        && provider.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c))
        && request.HttpContext.Features.Get<IHttpRequestFeature>()?.RawTarget?.Split('?', 2)[0] == path;

    // A provider's top-level return and the clean redirect to the app both carry cross-site metadata.
    private static bool IsNavigation(HttpRequest request) =>
        HttpMethods.IsGet(request.Method)
        && (
            request.Path.Value is "/" or OAuthRoutes.Authorize
            || PublicPages.Contains(request.Path)
            || IsCallback(request)
        )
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
