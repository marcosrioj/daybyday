using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Constants;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/tasks")]
public sealed class TaskPatchController(ITaskPatchService service) : ControllerBase
{
    // A field left out is unchanged. A field sent as null is cleared. DescriptionAppend adds text.
    [HttpPatch("{id}")]
    [RequestSizeLimit(PlanningLimits.MaxRecordRequestBytes)]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Patch(string id, [FromBody] TaskPatchDto request, CancellationToken ct) =>
        new(await service.Patch(id, request, ct));

    // Up to 100 tasks, edited in order. Each one succeeds or fails alone, and one undo reverses all of them.
    [HttpPatch("batch")]
    [RequestSizeLimit(PlanningLimits.MaxRecordRequestBytes)]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<TaskBatchResultDto[]>(StatusCodes.Status200OK)]
    public Task<TaskBatchResultDto[]> PatchBatch(
        [FromBody] TaskPatchItemDto[] request,
        CancellationToken ct
    ) => service.PatchBatch(request, ct);
}
