using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Models.Messages.Dtos.Email;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Messages.Business.Conversation.Email.Controllers;

// A saved message in the mailbox it is in. Whether it is read here is something else.
[ApiController]
[Route("api/messages/{id:guid}/mailbox")]
public sealed class MailboxMessagesController(IMailboxService service) : ControllerBase
{
    [HttpPatch]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Change(Guid id, [FromBody] MailboxChangeRequestDto request, CancellationToken ct) =>
        service.Change(id, request, ct);
}
