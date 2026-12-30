using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using DayByDay.Models.Messages.Dtos.Sms;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Messages.Business.Conversation.Sms.Controllers;

// What only text messages have: the phone of the user and what allows a text to another person.
[ApiController]
[Route("api/messages/sms")]
public sealed class SmsController(ISmsService service) : ControllerBase
{
    // The largest request holds the text of one message.
    private const int MaxRequestBytes = 16 * 1024;

    [HttpGet]
    [ProducesResponseType<SmsStatusDto>(StatusCodes.Status200OK)]
    public Task<SmsStatusDto> Status(CancellationToken ct) => service.Status(ct);

    [HttpPost("verifications")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status403Forbidden, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status429TooManyRequests, "application/json")]
    [ProducesResponseType<Guid>(StatusCodes.Status201Created)]
    public async Task<ActionResult<Guid>> StartVerification(
        [FromBody] SmsVerificationRequestDto request,
        CancellationToken ct
    ) => StatusCode(StatusCodes.Status201Created, await service.StartVerification(request, ct));

    [HttpPost("verifications/{id:guid}/resend")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status429TooManyRequests, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> ResendVerification(Guid id, CancellationToken ct) => service.ResendVerification(id, ct);

    // False for a wrong code. The code is not stored and not logged.
    [HttpPost("verifications/{id:guid}/check")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status429TooManyRequests, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status502BadGateway, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> CheckVerification(
        Guid id,
        [FromBody] SmsVerificationCheckRequestDto request,
        CancellationToken ct
    ) => service.CheckVerification(id, request, ct);

    [HttpDelete("phone")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Disconnect(CancellationToken ct) => service.Disconnect(ct);

    [HttpPut("settings")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Configure([FromBody] SmsSettingsRequestDto request, CancellationToken ct) =>
        service.Configure(request, ct);

    // What allows a text to this person.
    [HttpGet("people/{id:guid}/consents")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<SmsConsentDto[]>(StatusCodes.Status200OK)]
    public Task<SmsConsentDto[]> Consents(Guid id, CancellationToken ct) => service.Consents(id, ct);

    // Adds a record. An earlier one never changes.
    [HttpPost("people/{id:guid}/consents")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<Guid>(StatusCodes.Status201Created)]
    public async Task<ActionResult<Guid>> RecordConsent(
        Guid id,
        [FromBody] SmsConsentRequestDto request,
        CancellationToken ct
    ) => StatusCode(StatusCodes.Status201Created, await service.RecordConsent(id, request, ct));

    // Writes a message as the user's phone, as a participant or as somebody new. It works in simulation only.
    [HttpPost("simulation/inbound")]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Simulate([FromBody] SmsSimulationRequestDto request, CancellationToken ct) =>
        service.Simulate(request, ct);
}
