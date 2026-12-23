using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Constants;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/calendar")]
public sealed class EventPatchController(IEventPatchService service) : ControllerBase
{
    // A field left out is unchanged. A field sent as null is cleared. Scope picks one occurrence or the series.
    [HttpPatch("{id}")]
    [RequestSizeLimit(PlanningLimits.MaxRecordRequestBytes)]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Patch(string id, [FromBody] EventPatchDto request, CancellationToken ct) =>
        new(await service.Patch(id, request, ct));
}
