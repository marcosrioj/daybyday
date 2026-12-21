using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.Activity.Controllers;

[ApiController]
[Route("api/activity")]
public sealed class ActivityController(IActivityService service) : ControllerBase
{
    private const string TargetHeader = "DayByDay-Target";
    private const string SearchHeader = "DayByDay-Search";

    [HttpGet]
    public Task<ActivityPageDto> List(
        CancellationToken ct,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 50,
        [FromQuery] string? status = null,
        [FromQuery] string? action = null,
        [FromQuery] string? source = null,
        [FromQuery] Guid? interactionId = null,
        [FromQuery] bool changesOnly = false,
        [FromHeader(Name = TargetHeader)] string? target = null,
        [FromHeader(Name = SearchHeader)] string? search = null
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
            includeChanges: interactionId.HasValue && !Request.Headers.ContainsKey("Authorization"),
            // Model binding turns empty values into null. An empty filter must not return all activity.
            target: Request.Headers.ContainsKey(TargetHeader) ? target ?? "" : null,
            // The header keeps typed text out of request URLs and logs.
            search: search
        );

    [HttpPost]
    [ProducesResponseType<Guid>(StatusCodes.Status200OK)]
    public Task<Guid> Append([FromBody] ActivityAppendRequestDto request, CancellationToken ct) =>
        service.Append(request, null, Request.Headers.ContainsKey("Authorization"), ct);
}
