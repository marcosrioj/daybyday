using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace DayByDay.Api.Host.Configuration;

// Browser sessions live in this process, so restarting it signs everyone out.
internal sealed class BrowserSessions(TimeProvider clock) : IUserSessions
{
    private readonly ConcurrentDictionary<
        (string Authority, string Digest),
        (DateTimeOffset Expiry, Guid User)
    > sessions = new();
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    public string Issue(string authority, Guid user)
    {
        var now = clock.GetUtcNow();
        foreach (var pair in sessions)
        {
            if (pair.Value.Expiry <= now)
            {
                sessions.TryRemove(pair.Key, out _);
            }
        }
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        // AuthenticationProperties serializes expiry at second precision.
        sessions[(authority, Digest(token))] = (
            DateTimeOffset.FromUnixTimeSeconds(now.Add(Lifetime).ToUnixTimeSeconds()),
            user
        );
        return token;
    }

    public (DateTimeOffset Expiry, Guid User)? Lookup(string authority, string? token) =>
        token is { Length: 64 }
        && token.All(char.IsAsciiHexDigit)
        && sessions.TryGetValue((authority, Digest(token)), out var found)
        && found.Expiry > clock.GetUtcNow()
            ? found
            : null;

    public void Revoke(string authority, string? token)
    {
        if (token is { Length: 64 })
        {
            sessions.TryRemove((authority, Digest(token)), out _);
        }
    }

    public void RevokeUser(Guid userId)
    {
        foreach (var pair in sessions.Where(pair => pair.Value.User == userId))
        {
            sessions.TryRemove(pair.Key, out _);
        }
    }

    private static string Digest(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}

internal sealed class BrowserAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    BrowserSessions sessions
) : SignInAuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Name = "Browser";
    private string Authority => Request.Host.Value!;
    private string? Cookie => Request.Cookies[SessionCookies.Session];

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (
            Context.User.Identity?.IsAuthenticated == true
            || sessions.Lookup(Authority, Cookie) is not { } found
        )
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }
        // The session names its user, and every request acts for that user only.
        var ticket = new AuthenticationTicket(
            new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(RequestUser.Claim, found.User.ToString("D"))], Name)
            ),
            new AuthenticationProperties { ExpiresUtc = found.Expiry },
            Name
        );
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    protected override Task HandleSignInAsync(ClaimsPrincipal user, AuthenticationProperties? properties)
    {
        sessions.Revoke(Authority, Cookie);
        var id = Guid.TryParse(user.FindFirstValue(RequestUser.Claim), out var parsed) ? parsed : Guid.Empty;
        if (id == Guid.Empty)
        {
            throw ApiErrorException.Denied;
        }
        Response.Cookies.Append(SessionCookies.Session, sessions.Issue(Authority, id), CookieSettings());
        return Task.CompletedTask;
    }

    protected override Task HandleSignOutAsync(AuthenticationProperties? properties)
    {
        sessions.Revoke(Authority, Cookie);
        Response.Cookies.Delete(SessionCookies.Session, CookieSettings());
        return Task.CompletedTask;
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        throw ApiErrorException.Denied;

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        throw new ApiErrorException("insufficient_scope", StatusCodes.Status403Forbidden);

    // Lax allows an existing session to accompany a provider's top-level consent callback.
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
