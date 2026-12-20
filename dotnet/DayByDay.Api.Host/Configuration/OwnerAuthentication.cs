using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace DayByDay.Api.Host.Configuration;

// A single host owns the installation. Restarting it revokes all browser sessions.
internal sealed class BrowserSessions(TimeProvider clock)
{
    private readonly ConcurrentDictionary<(string Authority, string Digest), DateTimeOffset> sessions = new();
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    public string Issue(string authority)
    {
        var now = clock.GetUtcNow();
        foreach (var pair in sessions)
        {
            if (pair.Value <= now)
            {
                sessions.TryRemove(pair.Key, out _);
            }
        }
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        // AuthenticationProperties serializes expiry at second precision.
        sessions[(authority, Digest(token))] = DateTimeOffset.FromUnixTimeSeconds(
            now.Add(Lifetime).ToUnixTimeSeconds()
        );
        return token;
    }

    public DateTimeOffset? Expiry(string authority, string? token) =>
        token is { Length: 64 }
        && token.All(char.IsAsciiHexDigit)
        && sessions.TryGetValue((authority, Digest(token)), out var expiry)
        && expiry > clock.GetUtcNow()
            ? expiry
            : null;

    public void Revoke(string authority, string? token)
    {
        if (token is { Length: 64 })
        {
            sessions.TryRemove((authority, Digest(token)), out _);
        }
    }

    private static string Digest(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}

internal sealed class OwnerAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    BrowserSessions sessions
) : SignInAuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Name = "Owner";
    private string Authority => Request.Host.Value!;
    private string? Cookie => Request.Cookies[SessionCookies.Owner];

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (
            Context.User.Identity?.IsAuthenticated == true
            || sessions.Expiry(Authority, Cookie) is not { } expiry
        )
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }
        var ticket = new AuthenticationTicket(
            new ClaimsPrincipal(new ClaimsIdentity(Name)),
            new AuthenticationProperties { ExpiresUtc = expiry },
            Name
        );
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    protected override Task HandleSignInAsync(ClaimsPrincipal user, AuthenticationProperties? properties)
    {
        sessions.Revoke(Authority, Cookie);
        Response.Cookies.Append(SessionCookies.Owner, sessions.Issue(Authority), CookieSettings());
        return Task.CompletedTask;
    }

    protected override Task HandleSignOutAsync(AuthenticationProperties? properties)
    {
        sessions.Revoke(Authority, Cookie);
        Response.Cookies.Delete(SessionCookies.Owner, CookieSettings());
        return Task.CompletedTask;
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        throw ApiErrorException.Denied;

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        throw new ApiErrorException("insufficient_scope", StatusCodes.Status403Forbidden);

    // Lax allows an existing session to accompany Google's top-level consent callback.
    private static CookieOptions CookieSettings() =>
        new()
        {
            Secure = true,
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            MaxAge = BrowserSessions.Lifetime,
        };
}
