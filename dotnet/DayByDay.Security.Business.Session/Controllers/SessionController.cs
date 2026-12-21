using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Security.Business.Session.Controllers;

[ApiController]
[Route("api/session")]
public sealed class SessionController(ISessionService service) : ControllerBase
{
    private const string Failed = "/?google=failed";

    [AllowAnonymous]
    [HttpGet]
    public async Task<SessionDto> Session(CancellationToken ct)
    {
        var csrf = Request.Cookies[SessionCookies.Anti];
        if (!IsToken(csrf))
        {
            csrf = RandomToken();
            Response.Cookies.Append(SessionCookies.Anti, csrf, Options());
        }
        var ticket = await HttpContext.AuthenticateAsync();
        var session = await service.Get(csrf!, ticket.Properties?.ExpiresUtc, ct);
        // The page hides what a member cannot use. The server refuses it either way.
        var member =
            Guid.TryParse(ticket.Principal?.FindFirstValue(RequestUser.Claim), out var id)
            && !UserRoles.IsOwner(id);
        return member ? session with { Role = UserRoles.Member } : session;
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public Task<JsonResult> Login([FromBody] LoginRequestDto login, CancellationToken ct) =>
        Begin(new(), GooglePurpose.Login, login.ReturnTo, ct);

    [AllowAnonymous]
    [HttpPost("setup")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public Task<JsonResult> Setup([FromBody] GoogleClientRequestDto client, CancellationToken ct) =>
        Begin(client, GooglePurpose.Setup, null, ct);

    [HttpPost("google")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public Task<JsonResult> Google([FromBody] GoogleClientRequestDto client, CancellationToken ct) =>
        Begin(client, GooglePurpose.Integration, null, ct);

    private async Task<JsonResult> Begin(
        GoogleClientRequestDto client,
        GooglePurpose purpose,
        string? returnTo,
        CancellationToken ct
    )
    {
        var browser = RandomToken();
        var url = await service.Begin(client, Binding(browser), Origin, purpose, returnTo, ct);
        // Each tab keeps its own binding, even during simultaneous consent or login attempts.
        var state = QueryHelpers.ParseQuery(new Uri(url).Query)["state"].ToString();
        if (!IsToken(state))
        {
            throw new ApiErrorException("google_unavailable", 503);
        }
        Response.Cookies.Append(SessionCookies.Google + state, browser, Options(callback: true));
        return new JsonResult(url);
    }

    [AllowAnonymous]
    [HttpGet("google/callback")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    public async Task<LocalRedirectResult> Callback(CancellationToken ct)
    {
        var query = Request.Query;
        var state = query["state"].ToString();
        var name = SessionCookies.Google + state;
        if (query["state"].Count != 1 || !IsToken(state) || !IsToken(Request.Cookies[name]))
        {
            return LocalRedirect(Failed);
        }
        var code = query["code"].Count == 1 && !query.ContainsKey("error") ? query["code"].ToString() : "";
        try
        {
            var destination = await service.Complete(
                Binding(Request.Cookies[name]!),
                Origin,
                state,
                code,
                ct
            );
            if (destination.StartsWith("/#/", StringComparison.Ordinal))
            {
                // A sign-in always names its user. Without one the session is not started.
                var user = service.SignedInUserId ?? throw new ApiErrorException("google_consent_invalid");
                await HttpContext.SignInAsync(
                    new ClaimsPrincipal(
                        new ClaimsIdentity([new Claim(RequestUser.Claim, user.ToString("D"))], "Owner")
                    )
                );
                Response.Cookies.Append(SessionCookies.Anti, RandomToken(), Options());
            }
            return LocalRedirect(destination);
        }
        catch (ApiErrorException error)
        {
            return LocalRedirect(
                error.Message switch
                {
                    "signup_full" => "/?google=full",
                    "signup_limited" => "/?google=limited",
                    _ => Failed,
                }
            );
        }
        finally
        {
            Response.Cookies.Delete(name, Options(callback: true));
        }
    }

    [HttpPost("logout")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<bool> Logout()
    {
        await HttpContext.SignOutAsync();
        Response.Cookies.Append(SessionCookies.Anti, RandomToken(), Options());
        return true;
    }

    [HttpDelete("google")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Disconnect(CancellationToken ct) => service.Disconnect(ct);

    // The ingress middleware has already selected the canonical HTTPS authority.
    private string Origin => "https://" + Request.Host.Value;

    private string Binding(string browser)
    {
        // Consent begun by an owner must finish in that same, still valid session.
        var session = User.Identity?.IsAuthenticated == true ? Request.Cookies[SessionCookies.Owner] : null;
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(browser + session)));
    }

    private static bool IsToken(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);

    private static string RandomToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    private static CookieOptions Options(bool callback = false) =>
        new()
        {
            Secure = true,
            HttpOnly = true,
            SameSite = callback ? SameSiteMode.Lax : SameSiteMode.Strict,
            MaxAge = callback ? TimeSpan.FromMinutes(5) : null,
            Path = "/",
        };
}
