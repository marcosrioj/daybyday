using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.Activity.Controllers;

[ApiController]
[Route("api/activity")]
public sealed class ActivityController(IActivityService service) : ControllerBase
{
    [HttpGet]
    public Task<ActivityDto[]> List(
        CancellationToken ct,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 50,
        [FromQuery] string? status = null,
        [FromQuery] string? action = null,
        [FromQuery] string? source = null,
        [FromQuery] Guid? interactionId = null,
        [FromQuery] bool changesOnly = false
    ) =>
        service.List(
            offset,
            limit,
            status,
            action,
            source,
            interactionId,
            ct,
            changesOnly,
            includeChanges: interactionId.HasValue && !Request.Headers.ContainsKey("Authorization")
        );

    [HttpPost]
    [ProducesResponseType<Guid>(StatusCodes.Status200OK)]
    public Task<Guid> Append([FromBody] ActivityAppendRequestDto request, CancellationToken ct) =>
        service.Append(request, null, Request.Headers.ContainsKey("Authorization"), ct);
}
