using DayByDay.Models.Security.Dtos.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.Users.Controllers;

// The owner manages who can sign in. A member gets 403 owner_only.
[ApiController]
[OwnerOnly]
[Route("api/users")]
public sealed class UsersController(IUserService service) : ControllerBase
{
    [HttpGet]
    public Task<UserPageDto> List(CancellationToken ct) => service.List(ct);

    [HttpPost("{id:guid}/disabled")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Disable(Guid id, [FromQuery] bool value, CancellationToken ct) =>
        service.Disable(id, value, ct);

    [HttpDelete("{id:guid}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Remove(Guid id, CancellationToken ct) => service.Remove(id, ct);
}
