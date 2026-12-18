using DayByDay.Security;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Automation;

[ApiController, Route("api/automation")]
public sealed class RoutineController(RoutineService service, TimeProvider clock) : ControllerBase
{
    [HttpGet("routines")] public Task<Routine[]> List(CancellationToken ct) => service.List(ct);
    [HttpPost("preview")] public DateTimeOffset[] Preview(Trigger request) => Timeline.Preview(request.Cron, request.Zone, clock.GetUtcNow());
    [HttpPost("routines"), ProducesResponseType<Guid>(201)] public async Task<ActionResult<Guid>> Create(Routine body, CancellationToken ct) => StatusCode(201, await service.Save(body, true, ct));
    [HttpPut("routines/{id:guid}")] public Task<Guid> Edit(Guid id, Routine body, CancellationToken ct) => id == body.Id ? service.Save(body, false, ct) : throw ApiErrorException.Conflict;
    [HttpPost("routines/{id:guid}/run"), ProducesResponseType<Guid>(202)] public async Task<ActionResult<Guid>> Run(Guid id, RunRequest body, CancellationToken ct) => Accepted(await service.Run(id, body, ct));
    [HttpGet("runs")] public Task<Run[]> Runs(CancellationToken ct) => service.Runs(ct);
    [HttpPost("runs/{id:guid}/approve")] public Task<bool> Approve(Guid id, CancellationToken ct) => service.Decide(id, "approve", ct);
    [HttpPost("runs/{id:guid}/reject")] public Task<bool> Reject(Guid id, CancellationToken ct) => service.Decide(id, "reject", ct);
    [HttpPost("runs/{id:guid}/cancel")] public Task<bool> Cancel(Guid id, CancellationToken ct) => service.Decide(id, "cancel", ct);
}
