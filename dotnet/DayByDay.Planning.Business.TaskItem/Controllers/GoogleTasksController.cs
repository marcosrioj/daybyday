using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/google-tasks")]
public sealed class GoogleTasksController(IGoogleTasksService service) : ControllerBase
{
    [HttpGet]
    public Task<GoogleTaskPageDto> List(CancellationToken ct) => service.List(ct);

    // Filters, search and paging happen on the server. Fields=summary leaves out descriptions.
    [HttpGet("search")]
    public Task<GoogleTaskQueryPageDto> Search([FromQuery] GoogleTaskQueryDto filter, CancellationToken ct) =>
        service.Search(filter, ct);

    [HttpGet("changes")]
    public Task<GoogleTaskChangePageDto> Changes([FromQuery] DateTimeOffset since, CancellationToken ct) =>
        service.Changes(since, ct);

    // One task by its ID, without naming the list.
    [HttpGet("find/{id}")]
    public Task<GoogleTaskDto> Find(string id, CancellationToken ct) => service.Find(id, ct);

    [HttpGet("occurrences")]
    public Task<GoogleTaskOccurrencePageDto> Occurrences(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken ct
    ) => service.Occurrences(from, to, ct);

    [HttpGet("{id}")]
    public Task<GoogleTaskDto> Get(
        string id,
        [FromQuery, BindRequired] string listId,
        CancellationToken ct
    ) => service.Get(id, listId, ct);

    [HttpPost]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Create(
        [FromBody] GoogleTaskCreateRequestDto request,
        CancellationToken ct
    ) => new(await service.Create(request, ct));

    [HttpPut("{id}")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Update(
        string id,
        [FromBody] GoogleTaskUpdateRequestDto request,
        CancellationToken ct
    ) => new(await service.Update(id, request, ct));

    [HttpPut("{id}/completion")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> SetCompletion(
        string id,
        [FromBody] GoogleTaskCompletionRequestDto request,
        CancellationToken ct
    ) => new(await service.SetCompletion(id, request, ct));

    [HttpPost("{id}/complete-day")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status400BadRequest, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status502BadGateway, "application/json")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> CompleteDay(
        string id,
        [FromBody] GoogleTaskDayRequestDto request,
        CancellationToken ct
    ) => new(await service.CompleteDay(id, request, ct));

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
