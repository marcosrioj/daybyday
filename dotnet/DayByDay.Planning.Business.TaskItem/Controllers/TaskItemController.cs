using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
[Route("api/planning")]
public sealed class TaskItemController(ITaskItemService service) : ControllerBase
{
    [HttpGet("tasks")]
    public Task<TaskItemDto[]> List(
        CancellationToken ct,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 100
    ) => service.List(offset, limit, ct);

    [HttpGet("tasks/{id:guid}/history")]
    public Task<TaskItemDto[]> History(Guid id, CancellationToken ct) => service.History(id, ct);

    [HttpGet("today")]
    public Task<TodayDto> Today(CancellationToken ct) => service.Today(ct);

    [HttpPost("tasks")]
    [ProducesResponseType<Guid>(StatusCodes.Status201Created)]
    public async Task<ActionResult<Guid>> Create(
        [FromBody] TaskItemCreateRequestDto request,
        CancellationToken ct
    ) => StatusCode(StatusCodes.Status201Created, await service.Create(request, ct));

    [HttpPut("tasks/{id:guid}")]
    [ProducesResponseType<Guid>(StatusCodes.Status200OK)]
    public Task<Guid> Update(Guid id, [FromBody] TaskItemUpdateRequestDto request, CancellationToken ct) =>
        service.Update(id, request, ct);
}
