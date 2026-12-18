using DayByDay.Models.Security.Dtos.McpGrant;
using DayByDay.Security.Business.McpGrant.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.McpGrant.Controllers;

[ApiController]
[Route("api/mcp-access")]
public sealed class McpGrantController(IMcpGrantService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<McpGrantDto>(StatusCodes.Status200OK)]
    public Task<McpGrantDto> Profile(CancellationToken ct) => service.Get(ct);

    // The token is only available when issued. The stored grant contains its digest.
    [HttpPost]
    [Produces("application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Configure(
        [FromBody] McpGrantConfigureRequestDto request,
        CancellationToken ct
    ) => new(await service.Configure(request, ct));
}
