using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Messages.Business.Conversation.Controllers;

[ApiController]
[Route("api/messages/threads")]
public sealed class MessageThreadsController(IMessagesService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<MessageThreadPageDto>(StatusCodes.Status200OK)]
    public Task<MessageThreadPageDto> Threads(
        CancellationToken ct,
        [FromQuery] bool unread = false,
        [FromQuery] bool needsReview = false,
        [FromQuery] Guid? participantId = null,
        [FromQuery] string? itemKind = null,
        [FromQuery] string? itemId = null,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 20,
        [FromQuery] string? kind = null,
        [FromQuery] string? channel = null,
        [FromQuery] Guid? accountId = null,
        [FromQuery] string? state = null,
        [FromQuery] bool linkedOnly = false,
        [FromHeader(Name = SearchHeader.Name)] string? search = null
    ) =>
        service.Threads(
            new(
                SearchHeader.Read(search),
                unread,
                needsReview,
                participantId,
                itemKind,
                itemId,
                offset,
                limit,
                kind,
                channel,
                accountId,
                state,
                linkedOnly
            ),
            ct
        );

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<MessageThreadDto>(StatusCodes.Status200OK)]
    public Task<MessageThreadDto> Thread(Guid id, CancellationToken ct, [FromQuery] int offset = 0) =>
        service.Thread(id, offset, ct);

    [HttpPatch("{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Change(
        Guid id,
        [FromBody] MessageThreadChangeRequestDto request,
        CancellationToken ct
    ) => service.ChangeThread(id, request, ct);

    // Deletes the saved copy of an email conversation. Its mailbox keeps it.
    [HttpDelete("{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Delete(Guid id, CancellationToken ct) => service.DeleteThread(id, ct);

    // Links one more task or event to a conversation, or takes the link away. Nothing is sent.
    [HttpPut("{id:guid}/items/{itemKind}/{itemId}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Link(
        Guid id,
        string itemKind,
        string itemId,
        [FromBody] MessageLinkRequestDto request,
        CancellationToken ct
    ) => service.LinkThread(id, itemKind, itemId, request, ct);

    // Answers the last message of the conversation.
    [HttpPost("{id:guid}/reply")]
    [RequestSizeLimit(EmailLimits.MaxRequestBytes)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<MessageSendResultDto>(StatusCodes.Status200OK)]
    public Task<MessageSendResultDto> Reply(
        Guid id,
        [FromBody] MessageReplyRequestDto request,
        CancellationToken ct
    ) => service.Reply(new(ThreadId: id), request, ct);
}
