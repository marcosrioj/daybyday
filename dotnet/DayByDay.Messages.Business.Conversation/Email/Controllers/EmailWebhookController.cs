using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Models.Messages.Dtos.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Messages.Business.Conversation.Email.Controllers;

// Reached only through the private connector. Nobody is signed in: the feature verifies the Pub/Sub OIDC token. The address is
// part of the subscription at Google, so it stays as it is.
[ApiController]
[AllowAnonymous]
[Route(EmailPush.Path)]
public sealed class EmailWebhookController(IEmailWebhookService service) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status401Unauthorized, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status403Forbidden, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Receive([FromBody] EmailPushRequestDto request, CancellationToken ct) =>
        service.Receive(request, Request.Headers.Authorization.ToString(), ct);
}
