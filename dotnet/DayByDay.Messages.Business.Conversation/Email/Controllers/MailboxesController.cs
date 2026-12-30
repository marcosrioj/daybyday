using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Models.Messages.Dtos.Email;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Messages.Business.Conversation.Email.Controllers;

// What of a mailbox is saved here. An assistant has no way to change it.
[ApiController]
[Route("api/messages/mailboxes/{id:guid}")]
public sealed class MailboxesController(IMailboxService service) : ControllerBase
{
    [HttpPut("keep")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Keep(Guid id, [FromBody] MailboxKeepRequestDto request, CancellationToken ct) =>
        service.Keep(id, request, ct);

    // Has the worker look at new mail now. False when nothing of the mailbox is read.
    [HttpPost("check")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Check(Guid id, CancellationToken ct) => service.Check(id, ct);

    // Copies earlier mail. It only reads, and nothing else happens because of it.
    [HttpPost("import")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<Guid>(StatusCodes.Status201Created)]
    public async Task<ActionResult<Guid>> StartImport(
        Guid id,
        [FromBody] MailboxImportRequestDto request,
        CancellationToken ct
    ) => StatusCode(StatusCodes.Status201Created, await service.StartImport(id, request, ct));

    // What was copied stays.
    [HttpDelete("import")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> CancelImport(Guid id, CancellationToken ct) => service.CancelImport(id, ct);

    // Deletes everything of the mailbox that is saved here and saves nothing more. The mailbox keeps it.
    [HttpDelete("messages")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Clear(Guid id, CancellationToken ct) => service.Clear(id, ct);
}
