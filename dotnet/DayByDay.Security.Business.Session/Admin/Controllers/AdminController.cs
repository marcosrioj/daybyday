using DayByDay.Models.Security.Dtos.Admin;
using DayByDay.Security.Business.Session.Admin.Abstractions;
using DayByDay.Security.Business.Session.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.Admin.Controllers;

// Everything the owner administers lives here: the installation's variables, where the files are stored and what the
// host is set to. A member gets 403 owner_only, and so does every path under /api/admin even before it is routed.
[ApiController]
[OwnerOnly]
[Route("api/admin")]
public sealed class AdminController(IAdminService service) : ControllerBase
{
    [HttpGet("overview")]
    public Task<AdminOverviewDto> Overview(CancellationToken ct) => service.Overview(ct);

    [HttpGet("variables")]
    public Task<VariablePageDto> Variables(CancellationToken ct) => service.Variables(ct);

    [HttpPut("variables/{name}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> SetVariable(string name, [FromBody] VariableValueDto request, CancellationToken ct) =>
        service.SetVariable(name, request.Value, ct);

    // Removes the saved value, so the environment variable or the built-in default applies again.
    [HttpDelete("variables/{name}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> ResetVariable(string name, CancellationToken ct) => service.ResetVariable(name, ct);

    [HttpGet("storage")]
    public Task<StorageDto> Storage(CancellationToken ct) => service.Storage(ct);

    // Moves the files that still live outside the store into it.
    [HttpPost("storage/{area}/move")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> MoveStorage(string area, CancellationToken ct) => service.MoveStorage(area, ct);

    // Removes the stored files that nothing names.
    [HttpPost("storage/{area}/sweep")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> SweepStorage(string area, CancellationToken ct) => service.SweepStorage(area, ct);
}
