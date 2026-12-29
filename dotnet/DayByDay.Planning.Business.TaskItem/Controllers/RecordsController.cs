using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/records")]
public sealed class RecordsController(IRecordsService service) : ControllerBase
{
    // The title and the time of several tasks and events by ID. One that does not exist any more is left out.
    [HttpGet]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<RecordSummaryDto[]>(StatusCodes.Status200OK)]
    public Task<RecordSummaryDto[]> Find(
        [FromQuery(Name = "task")] string[]? taskIds,
        [FromQuery(Name = "event")] string[]? eventIds,
        CancellationToken ct
    ) => service.Find(taskIds, eventIds, ct);
}
