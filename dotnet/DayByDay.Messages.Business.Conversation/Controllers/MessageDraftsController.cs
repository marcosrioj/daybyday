using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Messages.Business.Conversation.Controllers;

[ApiController]
[Route("api/messages/drafts")]
public sealed class MessageDraftsController(IMessagesService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<MessageDraftPageDto>(StatusCodes.Status200OK)]
    public Task<MessageDraftPageDto> Drafts(
        CancellationToken ct,
        [FromQuery] string? channel = null,
        [FromQuery] Guid? accountId = null,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 20
    ) => service.Drafts(new(channel, accountId, offset, limit), ct);

    [HttpPost]
    [RequestSizeLimit(EmailLimits.MaxRequestBytes)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<MessageDraftResultDto>(StatusCodes.Status200OK)]
    public Task<MessageDraftResultDto> Create(
        [FromBody] MessageDraftRequestDto request,
        CancellationToken ct
    ) => service.CreateDraft(request, ct);

    // The draft with the message it would send now and the approval of that message.
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<MessageDraftDto>(StatusCodes.Status200OK)]
    public Task<MessageDraftDto> Draft(Guid id, CancellationToken ct) => service.Draft(id, ct);

    [HttpPut("{id:guid}")]
    [RequestSizeLimit(EmailLimits.MaxRequestBytes)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<MessageDraftResultDto>(StatusCodes.Status200OK)]
    public Task<MessageDraftResultDto> Update(
        Guid id,
        [FromBody] MessageDraftUpdateRequestDto request,
        CancellationToken ct
    ) => service.UpdateDraft(new(id), request, ct);

    [HttpDelete("{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Delete(Guid id, CancellationToken ct) => service.DeleteDraft(new(id), ct);

    // Approval is the one of the preview. After any change it is another one, and then nothing is sent.
    [HttpPost("{id:guid}/send")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<MessageSendResultDto>(StatusCodes.Status200OK)]
    public Task<MessageSendResultDto> Send(
        Guid id,
        [FromBody] MessageSendRequestDto request,
        CancellationToken ct
    ) => service.SendDraft(new(id), request, ct);
}
