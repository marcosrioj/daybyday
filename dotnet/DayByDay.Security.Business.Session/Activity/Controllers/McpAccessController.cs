using DayByDay.Common.Infrastructure.ApiErrorHandling;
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

    // The user's own rules for their assistants, and how long after a no they are asked again about the central memory.
    [HttpGet("settings")]
    public Task<McpSettingsDto> Settings(CancellationToken ct) => service.Settings(ct);

    [HttpPut("settings")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    public Task<bool> SaveSettings([FromBody] McpSettingsDto settings, CancellationToken ct) =>
        service.SaveSettings(settings, ct);
}
