using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/history")]
public sealed class HistoryController(IRecordHistoryService service) : ControllerBase
{
    [HttpGet]
    public Task<RecordVersionPageDto> List(
        [FromQuery] string kind,
        [FromQuery] string? recordId,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 20,
        CancellationToken ct = default
    ) => service.List(kind, recordId, offset, limit, ct);

    // Undoes the latest open operation, optionally of one record or one named operation. A batch undoes as a whole.
    [HttpPost("undo")]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Undo(
        [FromQuery] string? kind,
        [FromQuery] string? recordId,
        [FromQuery] string? operation,
        CancellationToken ct
    ) => new((await service.Undo(kind, recordId, operation, ct)).Operation);
}
