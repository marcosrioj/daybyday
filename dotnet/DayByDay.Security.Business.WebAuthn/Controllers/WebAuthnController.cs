using System.Text.Json;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.WebAuthn;
using DayByDay.Security.Business.WebAuthn.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.WebAuthn.Controllers;

[ApiController]
[Route("api/webauthn")]
public sealed class WebAuthnController(IWebAuthnService service) : ControllerBase
{
    [HttpGet("status")]
    [ProducesResponseType<WebAuthnStatusDto>(StatusCodes.Status200OK)]
    public Task<WebAuthnStatusDto> Status(CancellationToken ct) => service.Status(ct);

    // WebAuthn needs a fresh, single-use challenge bound to the browser on each POST.
    [HttpPost("options")]
    [ProducesResponseType<WebAuthnOptionsDto>(StatusCodes.Status200OK)]
    public Task<WebAuthnOptionsDto> Options(
        [FromBody] WebAuthnOptionsRequestDto request,
        CancellationToken ct
    ) => service.Options(request, Request.Cookies[SessionCookies.Cookie], ct);

    [HttpPost("register-options")]
    [ProducesResponseType<JsonElement>(StatusCodes.Status200OK)]
    public Task<JsonElement> RegisterOptions(CancellationToken ct) => service.RegisterOptions(ct);

    [HttpPost("configure")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Configure([FromBody] WebAuthnConfigureRequestDto request, CancellationToken ct) =>
        service.Configure(request, Request.Cookies[SessionCookies.Cookie], ct);
}
