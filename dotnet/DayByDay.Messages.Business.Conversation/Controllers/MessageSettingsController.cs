using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Messages.Business.Conversation.Controllers;

[ApiController]
[Route("api/messages/settings")]
public sealed class MessageSettingsController(IMessageSettingsService service) : ControllerBase
{
    [HttpPut("retention")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    public Task<bool> ChangeRetention([FromBody] MessageRetentionRequestDto request, CancellationToken ct) =>
        service.ChangeRetention(request, ct);

    [HttpGet("ai")]
    [ProducesResponseType<MessageAiDto>(StatusCodes.Status200OK)]
    public Task<MessageAiDto> Ai(CancellationToken ct) => service.Ai(ct);

    [HttpPut("ai")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> ChangeAi([FromBody] MessageAiRequestDto request, CancellationToken ct) =>
        service.ChangeAi(request, ct);

    // How many messages each step handled in the last days, and what failed. No text of a message.
    [HttpGet("activity")]
    [ProducesResponseType<MessageActivityDto>(StatusCodes.Status200OK)]
    public Task<MessageActivityDto> Activity(CancellationToken ct) => service.Activity(ct);
}
