using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.Activity.Controllers;

[ApiController]
[Route("api/mcp-access")]
public sealed class McpAccessController(IMcpAccessService service) : ControllerBase
{
    [HttpGet]
    public Task<McpAccessDto> Status(CancellationToken ct) => service.Status(ct);
}
