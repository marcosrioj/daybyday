using System.Security.Claims;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Integrations;
using DayByDay.Security.Business.Session.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.Controllers;

[ApiController]
[Route("api/session")]
public sealed class SessionController(ISessionService service) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet]
    public async Task<SessionDto> Session(CancellationToken ct)
    {
        var csrf = Request.Cookies[SessionCookies.Anti];
        if (!ConsentCookie.IsToken(csrf))
        {
            csrf = ConsentCookie.New();
            Response.Cookies.Append(SessionCookies.Anti, csrf, AntiForgery());
        }
        var ticket = await HttpContext.AuthenticateAsync();
        return await service.Get(csrf!, ticket.Properties?.ExpiresUtc, ct);
    }

    // Answers the provider's sign-in page, which sends the browser back to the callback below.
    [AllowAnonymous]
    [HttpPost("login")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Login([FromBody] LoginRequestDto login, CancellationToken ct)
    {
        var browser = ConsentCookie.New();
        var url = await service.SignIn(
            login,
            ConsentCookie.Binding(HttpContext, browser),
            ConsentCookie.Origin(HttpContext),
            ct
        );
        ConsentCookie.Write(HttpContext, url, browser);
        return new JsonResult(url);
    }

    // Every provider returns here, both after signing in and after connecting an account.
    [AllowAnonymous]
    [HttpGet("{provider}/callback")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    public async Task<LocalRedirectResult> Callback(string provider, CancellationToken ct)
    {
        var query = Request.Query;
        var state = query["state"].Count == 1 ? query["state"].ToString() : "";
        if (ConsentCookie.Read(HttpContext, state) is not { } browser)
        {
            return LocalRedirect(Failure(null));
        }
        var code = query["code"].Count == 1 && !query.ContainsKey("error") ? query["code"].ToString() : "";
        try
        {
            var result = await service.Complete(
                provider,
                ConsentCookie.Binding(HttpContext, browser),
                ConsentCookie.Origin(HttpContext),
                state,
                code,
                ct
            );
            if (result.UserId is { } user)
            {
                await HttpContext.SignInAsync(
                    new ClaimsPrincipal(
                        new ClaimsIdentity([new Claim(RequestUser.Claim, user.ToString("D"))], "Browser")
                    )
                );
                Response.Cookies.Append(SessionCookies.Anti, ConsentCookie.New(), AntiForgery());
            }
            return LocalRedirect(result.Destination);
        }
        catch (ApiErrorException error)
        {
            return LocalRedirect(Failure(error.Message));
        }
        finally
        {
            ConsentCookie.Delete(HttpContext, state);
        }
    }

    [HttpPost("logout")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<bool> Logout()
    {
        await HttpContext.SignOutAsync();
        Response.Cookies.Append(SessionCookies.Anti, ConsentCookie.New(), AntiForgery());
        return true;
    }

    // The page the browser returns to says what went wrong, in a word it can explain.
    private string Failure(string? error) =>
        error switch
        {
            "signup_full" => "/?signin=full",
            "signup_limited" => "/?signin=limited",
            "encryption_unavailable" => "/?signin=unavailable",
            "integration_in_use" => "/?integration=in-use",
            _ when User.Identity?.IsAuthenticated == true => "/?integration=failed",
            _ => "/?signin=failed",
        };

    private static CookieOptions AntiForgery() =>
        new()
        {
            Secure = true,
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
        };
}
