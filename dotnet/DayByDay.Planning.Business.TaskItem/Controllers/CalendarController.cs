using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Constants;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/calendar")]
public sealed class CalendarController(ICalendarService service) : ControllerBase
{
    [HttpGet]
    public Task<CalendarPageDto> List(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery] string zone,
        CancellationToken ct
    ) => service.List(from, to, zone, ct);

    [HttpGet("search")]
    public Task<CalendarQueryPageDto> Search([FromQuery] CalendarQueryDto filter, CancellationToken ct) =>
        service.Search(filter, ct);

    [HttpGet("changes")]
    public Task<CalendarChangePageDto> Changes([FromQuery] DateTimeOffset since, CancellationToken ct) =>
        service.Changes(since, ct);

    [HttpGet("{id}")]
    public Task<CalendarEventDto> Get(string id, CancellationToken ct) => service.Get(id, ct);

    [HttpPost]
    [RequestSizeLimit(PlanningLimits.MaxRecordRequestBytes)]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Create([FromBody] CalendarCreateRequestDto request, CancellationToken ct) =>
        new(await service.Create(request, ct));

    // Up to 100 events. A deletion with a body is a POST, because a DELETE carries none.
    [HttpPost("batch/delete")]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<CalendarBatchResultDto[]>(StatusCodes.Status200OK)]
    public Task<CalendarBatchResultDto[]> DeleteBatch(
        [FromBody] CalendarBatchDeleteItemDto[] request,
        CancellationToken ct
    ) => service.DeleteBatch(request, ct);

    [HttpPut("{id}")]
    [RequestSizeLimit(PlanningLimits.MaxRecordRequestBytes)]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Update(
        string id,
        [FromBody] CalendarUpdateRequestDto request,
        CancellationToken ct
    ) => new(await service.Update(id, request, ct));

    [HttpPut("{id}/completion")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> SetCompletion(
        string id,
        [FromBody] CalendarCompletionRequestDto request,
        CancellationToken ct
    ) => new(await service.SetCompletion(id, request, ct));

    [HttpDelete("{id}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status400BadRequest, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Delete(string id, [FromHeader(Name = "If-Match")] string etag, CancellationToken ct) =>
        service.Delete(id, etag, ct);
}
