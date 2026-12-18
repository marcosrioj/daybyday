using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Models.Automation.Dtos.Run;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Automation.Business.Run.Controllers;

[ApiController]
[Route("api/automation")]
public sealed class RunController(IRunService service) : ControllerBase
{
    [HttpGet("runs")]
    public Task<RunDto[]> GetAll(CancellationToken ct) => service.GetAll(ct);

    [HttpPost("routines/{id:guid}/run")]
    [ProducesResponseType<Guid>(StatusCodes.Status202Accepted)]
    public async Task<ActionResult<Guid>> RequestRun(
        Guid id,
        [FromBody] RunRequestDto request,
        CancellationToken ct
    ) => Accepted(await service.Request(id, request, ct));

    [HttpPost("runs/{id:guid}/cancel")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Cancel(Guid id, CancellationToken ct) => service.Cancel(id, ct);
}
