using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Messages.Business.Conversation.Controllers;

[ApiController]
[Route("api/messages")]
public sealed class MessagesController(IMessagesService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<MessageStatusDto>(StatusCodes.Status200OK)]
    public Task<MessageStatusDto> Status(CancellationToken ct) => service.Status(ct);

    [HttpPost("reprocess")]
    [ProducesResponseType<MessageReplayReport>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    public Task<MessageReplayReport> Reprocess(
        [FromBody] MessageReplayRequestDto request,
        CancellationToken ct
    ) => service.Reprocess(request, ct);

    // One message as a whole, with what was done with it.
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<MessageDto>(StatusCodes.Status200OK)]
    public Task<MessageDto> Message(Guid id, CancellationToken ct) => service.Message(id, ct);

    [HttpGet("{id:guid}/delivery")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<MessageDeliveryDto>(StatusCodes.Status200OK)]
    public Task<MessageDeliveryDto> Delivery(Guid id, CancellationToken ct) => service.Delivery(id, ct);

    // A file of a saved email, which only its mailbox holds.
    [HttpGet("{id:guid}/files/{fileId:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<EmailAttachmentContentDto>(StatusCodes.Status200OK)]
    public Task<EmailAttachmentContentDto> File(Guid id, Guid fileId, CancellationToken ct) =>
        service.File(id, fileId, ct);

    // Messages that belong to no conversation with certainty.
    [HttpGet("reviews")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<MessageReviewPageDto>(StatusCodes.Status200OK)]
    public Task<MessageReviewPageDto> Reviews(
        CancellationToken ct,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 20
    ) => service.Reviews(offset, limit, ct);

    [HttpPost("{id:guid}/review")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> ReviewMessage(Guid id, CancellationToken ct) => service.ReviewMessage(id, ct);

    // Adds or changes what OpenAI suggested because of this message, or dismisses it.
    [HttpPost("{id:guid}/suggestion")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> DecideSuggestion(
        Guid id,
        [FromBody] MessageSuggestionRequestDto request,
        CancellationToken ct
    ) => service.DecideSuggestion(id, request, ct);

    // Sends a new message that needs no draft. A text to somebody new goes through a draft and its approval.
    [HttpPost]
    [RequestSizeLimit(EmailLimits.MaxRequestBytes)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<MessageSendResultDto>(StatusCodes.Status200OK)]
    public Task<MessageSendResultDto> Send(
        [FromBody] MessageComposeRequestDto request,
        CancellationToken ct
    ) => service.SendMessage(request, ct);

    // Answers on the channel and from the account to which the message came.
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
    ) => service.Reply(new(id), request, ct);

    [HttpPost("{id:guid}/forward")]
    [RequestSizeLimit(EmailLimits.MaxRequestBytes)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<MessageSendResultDto>(StatusCodes.Status200OK)]
    public Task<MessageSendResultDto> Forward(
        Guid id,
        [FromBody] MessageForwardRequestDto request,
        CancellationToken ct
    ) => service.Forward(new(id), request, ct);

    // Shows exactly what would be sent, from which account and to whom. It saves and sends nothing.
    [HttpPost("preview")]
    [RequestSizeLimit(EmailLimits.MaxRequestBytes)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<MessagePreviewResultDto>(StatusCodes.Status200OK)]
    public Task<MessagePreviewResultDto> Preview(
        [FromBody] MessagePreviewRequestDto request,
        CancellationToken ct
    ) => service.Preview(request, ct);

    [HttpGet("notifications")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    [ProducesResponseType<MessageNotificationDto[]>(StatusCodes.Status200OK)]
    public Task<MessageNotificationDto[]> Notifications(CancellationToken ct) => service.Notifications(ct);

    [HttpPut("notifications/read")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> MarkNotificationsRead(
        [FromBody] MessageNotificationsReadRequestDto request,
        CancellationToken ct
    ) => service.MarkNotificationsRead(request, ct);

    // Does what waits for this user now. The worker of the host does the same every few seconds.
    [HttpPost("run")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Run(CancellationToken ct) => service.Run(ct);
}
