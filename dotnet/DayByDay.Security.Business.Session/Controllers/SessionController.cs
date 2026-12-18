using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.Controllers;

[ApiController]
[Route("api/session")]
public sealed class SessionController(ISessionService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<SessionDto>(StatusCodes.Status200OK)]
    public Task<SessionDto> Session(CancellationToken ct)
    {
        var csrf = Request.Cookies[SessionCookies.Anti];
        if (csrf?.Length != 64)
        {
            csrf = Crypto.Token();
            Response.Cookies.Append(SessionCookies.Anti, csrf, Options());
        }
        return service.Get(Request.Cookies[SessionCookies.Cookie], csrf, ct);
    }

    [HttpPost("setup")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Setup([FromBody] SessionSetupRequestDto body, CancellationToken ct)
    {
        var (session, mcpKey) = await service.Setup(body, ct);
        IssueCookies(session);
        return new JsonResult(mcpKey);
    }

    [HttpPost("unlock")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<bool> Unlock([FromBody] SessionUnlockRequestDto body, CancellationToken ct) =>
        IssueCookies(await service.Unlock(body, ct));

    [HttpPost("change")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Change([FromBody] SessionChangeRequestDto body, CancellationToken ct) =>
        service.Change(body, ct);

    [HttpPost("lock")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<bool> Lock(CancellationToken ct)
    {
        var locked = await service.Lock(ct);
        Response.Cookies.Delete(SessionCookies.Cookie, Options());
        return locked;
    }

    [HttpPost("activity")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Activity(CancellationToken ct) =>
        service.Activity(Request.Cookies[SessionCookies.Cookie], ct);

    private bool IssueCookies(string token)
    {
        Response.Cookies.Append(SessionCookies.Cookie, token, Options());
        Response.Cookies.Append(SessionCookies.Anti, Crypto.Token(), Options());
        return true;
    }

    private static CookieOptions Options() =>
        new()
        {
            Secure = true,
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
        };
}
