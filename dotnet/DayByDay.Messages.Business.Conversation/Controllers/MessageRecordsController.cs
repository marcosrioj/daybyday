using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Models.Messages.Dtos.Conversation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Messages.Business.Conversation.Controllers;

// What messages know about one task or event.
[ApiController]
[Route("api/messages/records")]
public sealed class MessageRecordsController(IMessagesService service) : ControllerBase
{
    [HttpGet("{itemKind}/{itemId}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<MessageRecordDto>(StatusCodes.Status200OK)]
    public Task<MessageRecordDto> Record(string itemKind, string itemId, CancellationToken ct) =>
        service.Record(itemKind, itemId, ct);

    [HttpPut("{itemKind}/{itemId}/reminder")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> SetReminder(
        string itemKind,
        string itemId,
        [FromBody] MessageReminderRequestDto request,
        CancellationToken ct
    ) => service.SetReminder(itemKind, itemId, request, ct);
}
