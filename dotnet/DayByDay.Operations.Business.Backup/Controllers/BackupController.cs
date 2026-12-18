using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Models.Operations.Dtos.Backup;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Operations.Business.Backup.Controllers;

[ApiController]
[Route("api/operations/backups")]
public sealed class BackupController(IBackupService service) : ControllerBase
{
    [HttpGet]
    public Task<BackupReportDto> Get(CancellationToken ct) => service.Report(ct);

    [HttpPost]
    [ProducesResponseType<Guid>(StatusCodes.Status202Accepted)]
    public async Task<ActionResult<Guid>> Queue(CancellationToken ct) => Accepted(await service.Request(ct));
}
