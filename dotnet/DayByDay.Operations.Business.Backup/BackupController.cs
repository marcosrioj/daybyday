using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Operations;

[ApiController, Route("api/operations/backups")]
public sealed class BackupController(BackupService service) : ControllerBase
{
    [HttpGet] public Task<BackupReport> Get(CancellationToken ct) => service.Report(ct);
    [HttpPost, ProducesResponseType<Guid>(202)] public async Task<ActionResult<Guid>> Queue(CancellationToken ct) => Accepted(await service.Request(ct));
}
