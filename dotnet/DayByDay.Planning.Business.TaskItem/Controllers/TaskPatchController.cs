using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/google-tasks")]
public sealed class TaskPatchController(ITaskPatchService service) : ControllerBase
{
    // A field left out is unchanged. A field sent as null is cleared. DescriptionAppend adds text.
    [HttpPatch("{id}")]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Patch(string id, [FromBody] TaskPatchDto request, CancellationToken ct) =>
        new(await service.Patch(id, request, ct));
}
