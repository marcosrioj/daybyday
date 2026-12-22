using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Security.Business.Session.Integrations;

// Ties a consent attempt to the browser that began it. Each attempt has its own cookie, so several tabs can sign in or
// connect at the same time.
internal static class ConsentCookie
{
    public static string New() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    public static bool IsToken(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);

    // The consent page carries the attempt's state, which every OAuth provider sends back.
    public static void Write(HttpContext context, string url, string browser)
    {
        var state = QueryHelpers.ParseQuery(new Uri(url).Query)["state"].ToString();
        if (!IsToken(state))
        {
            throw new ApiErrorException("provider_unavailable", 503);
        }
        context.Response.Cookies.Append(SessionCookies.Consent + state, browser, Options());
    }

    public static string? Read(HttpContext context, string state) =>
        IsToken(state)
        && context.Request.Cookies[SessionCookies.Consent + state] is { } value
        && IsToken(value)
            ? value
            : null;

    public static void Delete(HttpContext context, string state) =>
        context.Response.Cookies.Delete(SessionCookies.Consent + state, Options());

    // Consent begun in a session must finish in that same, still valid session.
    public static string Binding(HttpContext context, string browser)
    {
        var session =
            context.User.Identity?.IsAuthenticated == true
                ? context.Request.Cookies[SessionCookies.Session]
                : null;
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(browser + session)));
    }

    // The ingress middleware has already selected the canonical HTTPS authority.
    public static string Origin(HttpContext context) => "https://" + context.Request.Host.Value;

    private static CookieOptions Options() =>
        new()
        {
            Secure = true,
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            MaxAge = TimeSpan.FromMinutes(5),
            Path = "/",
        };
}
