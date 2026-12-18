using DayByDay.Models.Planning.Dtos.GoogleConnection;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/google")]
public sealed class GoogleConnectionController(IGoogleConnectionService service) : ControllerBase
{
    [HttpPost("authorize")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Authorize(
        [FromBody] GoogleAuthorizeRequestDto request,
        CancellationToken ct
    ) => new(await service.Authorize(request, ct));

    [HttpPost("connect")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Connect([FromBody] GoogleConnectRequestDto request, CancellationToken ct) =>
        service.Connect(request, ct);

    [HttpDelete("connection")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Disconnect(CancellationToken ct) => service.Disconnect(ct);
}
