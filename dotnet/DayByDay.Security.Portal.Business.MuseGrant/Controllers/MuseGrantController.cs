using DayByDay.Models.Security.Dtos.MuseGrant;
using DayByDay.Security.Portal.Business.MuseGrant.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Portal.Business.MuseGrant.Controllers;

[ApiController]
[Route("api/muse")]
public sealed class MuseGrantController(IMuseGrantService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<MuseGrantDto>(StatusCodes.Status200OK)]
    public Task<MuseGrantDto> Profile(CancellationToken ct) => service.Get(ct);

    // The token is only available when issued. The stored grant contains its digest.
    [HttpPost]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Configure([FromBody] MuseGrantConfigureRequestDto request, CancellationToken ct) =>
        new(await service.Configure(request, ct));
}
