using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Models.Messages.Dtos.Conversation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Messages.Business.Conversation.Controllers;

// The people with whom the user writes, whatever the channel.
[ApiController]
[Route("api/messages/people")]
public sealed class MessagePeopleController(IMessagesService service) : ControllerBase
{
    // Everybody that the user blocked, on every channel.
    [HttpGet("blocked")]
    [ProducesResponseType<MessagePersonDto[]>(StatusCodes.Status200OK)]
    public Task<MessagePersonDto[]> Blocked(CancellationToken ct) => service.Blocked(ct);

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Update(
        Guid id,
        [FromBody] MessageParticipantUpdateRequestDto request,
        CancellationToken ct
    ) => service.UpdateParticipant(id, request, ct);

    [HttpDelete("{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Remove(Guid id, CancellationToken ct) => service.RemoveParticipant(id, ct);

    // Nothing that a blocked person writes is kept. Their conversations close.
    [HttpPost("{id:guid}/block")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Block(Guid id, [FromBody] MessageBlockRequestDto request, CancellationToken ct) =>
        service.BlockParticipant(id, request, ct);
}
