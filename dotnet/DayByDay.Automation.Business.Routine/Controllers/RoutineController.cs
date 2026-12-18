using DayByDay.Automation.Business.Routine.Abstractions;
using DayByDay.Models.Automation.Dtos.Routine;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Automation.Business.Routine.Controllers;

[ApiController]
[Route("api/automation")]
public sealed class RoutineController(IRoutineService service) : ControllerBase
{
    [HttpGet("routines")]
    public Task<RoutineDto[]> GetAll(CancellationToken ct) => service.GetAll(ct);

    [HttpPost("preview")]
    [ProducesResponseType<DateTimeOffset[]>(StatusCodes.Status200OK)]
    public Task<DateTimeOffset[]> Preview(
        [FromBody] RoutinePreviewRequestDto request,
        CancellationToken ct
    ) => service.Preview(request, ct);

    [HttpPost("routines")]
    [ProducesResponseType<Guid>(StatusCodes.Status201Created)]
    public async Task<ActionResult<Guid>> Create(
        [FromBody] RoutineCreateRequestDto request,
        CancellationToken ct
    ) => StatusCode(StatusCodes.Status201Created, await service.Create(request, ct));

    [HttpPut("routines/{id:guid}")]
    [ProducesResponseType<Guid>(StatusCodes.Status200OK)]
    public Task<Guid> Update(Guid id, [FromBody] RoutineUpdateRequestDto request, CancellationToken ct) =>
        service.Update(id, request, ct);
}
