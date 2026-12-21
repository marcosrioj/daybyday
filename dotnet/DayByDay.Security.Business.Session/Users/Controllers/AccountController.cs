using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Security.Dtos.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Security.Business.Session.Users.Controllers;

// A signed-in member removes their own account. The owner's account is the installation and answers 409.
[ApiController]
[Route("api/account")]
public sealed class AccountController(IUserService service) : ControllerBase
{
    [HttpPost("removal")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Remove([FromBody] AccountRemovalRequestDto request, CancellationToken ct) =>
        service.RemoveAccount(request, ct);
}
