using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Constants;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/attachments")]
public sealed class AttachmentsController(IAttachmentService service) : ControllerBase
{
    [HttpGet]
    public Task<AttachmentDto[]> List(
        [FromQuery] string kind,
        [FromQuery] string ownerId,
        CancellationToken ct
    ) => service.List(kind, ownerId, ct);

    [HttpGet("{id}")]
    public Task<AttachmentContentDto> Read(string id, CancellationToken ct) => service.Read(id, null, ct);

    [HttpPost]
    [RequestSizeLimit(PlanningLimits.MaxAttachmentRequestBytes)]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Add(
        [FromQuery] string kind,
        [FromQuery] string ownerId,
        [FromBody] AttachmentCreateRequestDto request,
        CancellationToken ct
    ) => new(await service.Add(kind, ownerId, request, ct));

    [HttpDelete("{id}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Delete(string id, CancellationToken ct) => service.Delete(id, null, ct);
}
