using Microsoft.AspNetCore.Mvc;
namespace DayByDay.Planning;

[ApiController, Route("api/planning")]
public sealed class TaskItemController(TaskItemService service) : ControllerBase
{
    [HttpGet("tasks")]
    public Task<TaskItemDto[]> List(CancellationToken ct, int offset = 0, int limit = 100) => service.List(offset, limit, ct);
    [HttpGet("tasks/{id:guid}/history")]
    public Task<TaskItemDto[]> History(Guid id, CancellationToken ct) => service.History(id, ct);
    [HttpGet("today")]
    public Task<TodayDto> Today(CancellationToken ct) => service.Today(ct);
    [HttpPost("tasks")]
    [ProducesResponseType<Guid>(201)]
    public async Task<ActionResult<Guid>> Create(TaskItemDto dto, CancellationToken ct) => StatusCode(201, await service.Save(dto, true, ct));
    [HttpPut("tasks/{id:guid}")]
    public Task<Guid> Update(Guid id, TaskItemDto dto, CancellationToken ct) => id == dto.Id && dto.Version > 0 ? service.Save(dto, false, ct) : throw new ApiErrorException("invalid_id");
}
