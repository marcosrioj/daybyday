using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.Activity.Controllers;

[ApiController]
[Route("api/mcp-access")]
public sealed class McpAccessController(IMcpAccessService service) : ControllerBase
{
    [HttpGet]
    public Task<McpAccessDto> Status(CancellationToken ct) => service.Status(ct);

    [HttpPost]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Issue([FromBody] McpAccessRequestDto request, CancellationToken ct) =>
        new(await service.Issue(request, ct));

    [HttpDelete]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Revoke([FromQuery] string expectedKeyId, CancellationToken ct) =>
        service.Revoke(expectedKeyId, ct);
}
