using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/task-lists")]
public sealed class TaskListsController(ITaskListService service) : ControllerBase
{
    [HttpPost]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Create([FromBody] TaskListWriteRequestDto request, CancellationToken ct) =>
        new(await service.Create(request.Title, ct));

    [HttpPut("{id}")]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Rename(
        string id,
        [FromBody] TaskListWriteRequestDto request,
        CancellationToken ct
    ) => new(await service.Rename(id, request.Title, ct));

    // Tasks in the list go to the list named by moveTo, or are deleted when deleteTasks is true.
    [HttpDelete("{id}")]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Delete(
        string id,
        [FromQuery] string? moveTo,
        [FromQuery] bool deleteTasks,
        CancellationToken ct
    ) => new(await service.Delete(id, moveTo, deleteTasks, ct));
}
