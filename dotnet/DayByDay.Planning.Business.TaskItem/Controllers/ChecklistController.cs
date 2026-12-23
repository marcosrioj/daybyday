using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Constants;
using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/tasks/{taskId}/items")]
public sealed class ChecklistController(ITaskChecklistService service) : ControllerBase
{
    [HttpGet]
    public Task<ChecklistDto> List(string taskId, CancellationToken ct) => service.List(taskId, ct);

    [HttpPost]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Add(
        string taskId,
        [FromBody] ChecklistItemCreateRequestDto request,
        [FromHeader(Name = "If-Match")] string? etag,
        CancellationToken ct
    ) => new(await service.Add(taskId, etag, request, ct));

    // Finds each item by its key and answers what it did to each one. An existing item keeps its checked state.
    [HttpPut]
    [RequestSizeLimit(PlanningLimits.MaxRecordRequestBytes)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ChecklistUpsertResultDto>(StatusCodes.Status200OK)]
    public Task<ChecklistUpsertResultDto> Upsert(
        string taskId,
        [FromBody] ChecklistItemUpsertDto[] request,
        [FromHeader(Name = "If-Match")] string? etag,
        CancellationToken ct
    ) => service.Upsert(taskId, etag, request, ct);

    [HttpPatch("{itemId}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Update(
        string taskId,
        string itemId,
        [FromBody] ChecklistItemUpdateRequestDto request,
        CancellationToken ct
    ) => service.Update(taskId, itemId, request, ct);

    [HttpDelete("{itemId}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Delete(string taskId, string itemId, CancellationToken ct) =>
        service.Delete(taskId, itemId, ct);
}
