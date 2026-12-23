using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Constants;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/tasks")]
public sealed class TasksController(ITasksService service) : ControllerBase
{
    [HttpGet]
    public Task<TaskPageDto> List(CancellationToken ct) => service.List(ct);

    // Filters, search and paging happen on the server. Fields=summary leaves out descriptions.
    [HttpGet("search")]
    public Task<TaskQueryPageDto> Search([FromQuery] TaskQueryDto filter, CancellationToken ct) =>
        service.Search(filter, ct);

    [HttpGet("changes")]
    public Task<TaskChangePageDto> Changes([FromQuery] DateTimeOffset since, CancellationToken ct) =>
        service.Changes(since, ct);

    // One task by its ID, without naming the list.
    [HttpGet("find/{id}")]
    public Task<TaskDto> Find(string id, CancellationToken ct) => service.Find(id, ct);

    // Without a limit it answers every date in the range.
    [HttpGet("occurrences")]
    public Task<TaskOccurrencePageDto> Occurrences(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken ct,
        [FromQuery] int offset = 0,
        [FromQuery] int? limit = null
    ) => service.Occurrences(from, to, offset, limit, ct);

    [HttpGet("{id}")]
    public Task<TaskDto> Get(string id, [FromQuery, BindRequired] string listId, CancellationToken ct) =>
        service.Get(id, listId, ct);

    [HttpPost]
    [RequestSizeLimit(PlanningLimits.MaxRecordRequestBytes)]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Create([FromBody] TaskCreateRequestDto request, CancellationToken ct) =>
        new(await service.Create(request, ct));

    // Up to 100 tasks, created in order. Each one succeeds or fails alone, and one undo reverses all of them.
    [HttpPost("batch")]
    [RequestSizeLimit(PlanningLimits.MaxRecordRequestBytes)]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<TaskBatchResultDto[]>(StatusCodes.Status200OK)]
    public Task<TaskBatchResultDto[]> CreateBatch(
        [FromBody] TaskBatchCreateItemDto[] request,
        CancellationToken ct
    ) => service.CreateBatch(request, ct);

    // Up to 100 tasks with their subtasks. A deletion with a body is a POST, because a DELETE carries none.
    [HttpPost("batch/delete")]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<TaskBatchResultDto[]>(StatusCodes.Status200OK)]
    public Task<TaskBatchResultDto[]> DeleteBatch(
        [FromBody] TaskBatchDeleteItemDto[] request,
        CancellationToken ct
    ) => service.DeleteBatch(request, ct);

    [HttpPut("{id}")]
    [RequestSizeLimit(PlanningLimits.MaxRecordRequestBytes)]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Update(
        string id,
        [FromBody] TaskUpdateRequestDto request,
        CancellationToken ct
    ) => new(await service.Update(id, request, ct));

    [HttpPut("{id}/completion")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> SetCompletion(
        string id,
        [FromBody] TaskCompletionRequestDto request,
        CancellationToken ct
    ) => new(await service.SetCompletion(id, request, ct));

    [HttpDelete("{id}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status400BadRequest, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Delete(
        string id,
        [FromQuery] string listId,
        [FromHeader(Name = "If-Match")] string etag,
        CancellationToken ct
    ) => service.Delete(id, listId, etag, ct);
}
