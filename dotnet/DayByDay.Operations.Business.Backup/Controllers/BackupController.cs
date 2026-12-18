using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Operations.Dtos.Backup;
using DayByDay.Operations.Business.Backup.Abstractions;
using DayByDay.Operations.Business.Backup.Archive;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Operations.Business.Backup.Controllers;

[ApiController]
[Route("api/backups")]
public sealed class BackupController(IBackupService service) : ControllerBase
{
    private const string Binary = "application/octet-stream";

    [HttpGet]
    public Task<BackupPageDto> List(
        CancellationToken ct,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 20
    ) => service.List(offset, limit, ct);

    [HttpPost]
    [ProducesResponseType<Guid>(StatusCodes.Status201Created)]
    public async Task<ActionResult<Guid>> Create(CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await service.Create(ct));

    [HttpPost("upload")]
    [Consumes(Binary)]
    [RequestSizeLimit(BackupArchive.MaxBytes)]
    [ProducesResponseType<Guid>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<Guid>> Upload(CancellationToken ct) =>
        StatusCode(
            StatusCodes.Status201Created,
            await service.Upload(Request.Body, Request.ContentLength, ct)
        );

    [HttpGet("{id:guid}/download")]
    [Produces(Binary)]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK)]
    public async Task<FileStreamResult> Download(Guid id, CancellationToken ct)
    {
        var file = await service.Download(id, ct);
        return File(file.Content, Binary, file.FileName);
    }

    [HttpPost("{id:guid}/restore")]
    [ProducesResponseType<Guid>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict)]
    public Task<Guid> Restore(Guid id, [FromBody] BackupRestoreRequestDto request, CancellationToken ct) =>
        service.Restore(id, request.Confirmation, ct);
}
