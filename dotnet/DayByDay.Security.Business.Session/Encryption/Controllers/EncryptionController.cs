using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Security.Dtos.Encryption;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.Encryption.Controllers;

// The key of the signed-in user. No route returns the key itself, and no MCP tool reaches these.
[ApiController]
[Route("api/encryption")]
public sealed class EncryptionController(IEncryptionService service) : ControllerBase
{
    [HttpGet]
    public Task<EncryptionDto> Status(CancellationToken ct) => service.Status(ct);

    [HttpPost("key")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    public Task<bool> ChangeKey(CancellationToken ct) => service.ChangeKey(ct);
}
