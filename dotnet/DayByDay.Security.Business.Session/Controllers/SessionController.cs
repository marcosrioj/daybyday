using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.Controllers;

[ApiController]
[Route("api/session")]
public sealed class SessionController(ISessionService service) : ControllerBase
{
    private const string Failed = "/?google=failed";

    [HttpGet]
    public Task<SessionDto> Session(CancellationToken ct)
    {
        var csrf = Request.Cookies[SessionCookies.Anti];
        if (csrf is not { Length: 64 } || !csrf.All(char.IsAsciiHexDigit))
        {
            csrf = RandomToken();
            Response.Cookies.Append(SessionCookies.Anti, csrf, Options());
        }
        return service.Get(csrf, ct);
    }

    [HttpPost("google")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Google([FromBody] GoogleClientRequestDto client, CancellationToken ct)
    {
        var browser = RandomToken();
        var url = await service.Begin(client, browser, ct);
        Response.Cookies.Append(SessionCookies.Google, browser, Options(callback: true));
        return new JsonResult(url);
    }

    [HttpGet("google/callback")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    public async Task<LocalRedirectResult> Callback(CancellationToken ct)
    {
        var query = Request.Query;
        if (Request.Cookies[SessionCookies.Google] is not { Length: 64 } browser || query["state"].Count != 1)
        {
            return LocalRedirect(Failed);
        }
        var code = query["code"].Count == 1 && !query.ContainsKey("error") ? query["code"].ToString() : "";
        try
        {
            var connected = await service.Complete(browser, query["state"].ToString(), code, ct);
            Response.Cookies.Delete(SessionCookies.Google, Options(callback: true));
            return LocalRedirect(connected ? "/?google=connected" : Failed);
        }
        catch (ApiErrorException)
        {
            return LocalRedirect(Failed);
        }
    }

    [HttpDelete("google")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<bool> Disconnect(CancellationToken ct)
    {
        var result = await service.Disconnect(ct);
        Response.Cookies.Delete(SessionCookies.Google, Options(callback: true));
        return result;
    }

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
