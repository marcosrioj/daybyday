using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Sms.Business.Message.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Sms.Business.Message.Controllers;

[ApiController]
[Route("api/sms")]
public sealed class SmsController(ISmsService service) : ControllerBase
{
    // The largest request holds the text of one message.
    private const int MaxRequestBytes = 16 * 1024;

    [HttpGet]
    public Task<SmsStatusDto> Status(CancellationToken ct) => service.Status(ct);

    // ---- the user's phone ----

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

    // ---- one task or event ----

    [HttpGet("items/{itemKind}/{itemId}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<SmsItemDto>(StatusCodes.Status200OK)]
    public Task<SmsItemDto> Item(string itemKind, string itemId, CancellationToken ct) =>
        service.Item(itemKind, itemId, ct);

    [HttpPut("items/{itemKind}/{itemId}/reminder")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> SetReminder(
        string itemKind,
        string itemId,
        [FromBody] SmsReminderRequestDto request,
        CancellationToken ct
    ) => service.SetReminder(itemKind, itemId, request, ct);

    // Shows the final text, its segments and its estimated cost. It saves and sends nothing.
    [HttpPost("preview")]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<SmsPreviewResultDto>(StatusCodes.Status200OK)]
    public Task<SmsPreviewResultDto> Preview([FromBody] SmsPreviewRequestDto request, CancellationToken ct) =>
        service.Preview(request, ct);

    // ---- participants and what allows a message to them ----

    [HttpPut("participants/{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> UpdateParticipant(
        Guid id,
        [FromBody] SmsParticipantUpdateRequestDto request,
        CancellationToken ct
    ) => service.UpdateParticipant(id, request, ct);

    [HttpDelete("participants/{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> RemoveParticipant(Guid id, CancellationToken ct) => service.RemoveParticipant(id, ct);

    // Nothing that a blocked person writes is kept. Their conversations close.
    [HttpPost("participants/{id:guid}/block")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> BlockParticipant(
        Guid id,
        [FromBody] SmsBlockRequestDto request,
        CancellationToken ct
    ) => service.BlockParticipant(id, request, ct);

    [HttpGet("participants/{id:guid}/consents")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<SmsConsentDto[]>(StatusCodes.Status200OK)]
    public Task<SmsConsentDto[]> Consents(Guid id, CancellationToken ct) => service.Consents(id, ct);

    // Adds a record. An earlier one never changes.
    [HttpPost("participants/{id:guid}/consents")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<Guid>(StatusCodes.Status201Created)]
    public async Task<ActionResult<Guid>> RecordConsent(
        Guid id,
        [FromBody] SmsConsentRequestDto request,
        CancellationToken ct
    ) => StatusCode(StatusCodes.Status201Created, await service.RecordConsent(id, request, ct));

    // ---- conversations ----

    [HttpGet("threads")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<SmsThreadPageDto>(StatusCodes.Status200OK)]
    public Task<SmsThreadPageDto> Threads(
        CancellationToken ct,
        [FromQuery] bool unread = false,
        [FromQuery] bool needsReview = false,
        [FromQuery] Guid? participantId = null,
        [FromQuery] string? itemKind = null,
        [FromQuery] string? itemId = null,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 20,
        [FromQuery] string? kind = null,
        [FromHeader(Name = SmsHeader.Search)] string? search = null
    ) =>
        service.Threads(
            new(
                SmsHeader.Read(search),
                unread,
                needsReview,
                participantId,
                itemKind,
                itemId,
                offset,
                limit,
                kind
            ),
            ct
        );

    [HttpGet("threads/{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<SmsThreadDto>(StatusCodes.Status200OK)]
    public Task<SmsThreadDto> Thread(Guid id, CancellationToken ct) => service.Thread(id, ct);

    [HttpPatch("threads/{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> ChangeThread(
        Guid id,
        [FromBody] SmsThreadChangeRequestDto request,
        CancellationToken ct
    ) => service.ChangeThread(id, request, ct);

    // Links one more task or event to a conversation, or takes the link away. Nothing is sent.
    [HttpPut("threads/{id:guid}/items/{itemKind}/{itemId}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> LinkThread(
        Guid id,
        string itemKind,
        string itemId,
        [FromBody] SmsLinkRequestDto request,
        CancellationToken ct
    ) => service.LinkThread(id, itemKind, itemId, request, ct);

    // Sends only with the approval of exactly this message.
    [HttpPost("threads/{id:guid}/reply")]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<SmsSendResultDto>(StatusCodes.Status200OK)]
    public Task<SmsSendResultDto> Reply(
        Guid id,
        [FromBody] SmsReplyRequestDto request,
        CancellationToken ct
    ) => service.Reply(id, request, ct);

    // Messages that belong to no conversation with certainty.
    [HttpGet("reviews")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<SmsReviewPageDto>(StatusCodes.Status200OK)]
    public Task<SmsReviewPageDto> Reviews(
        CancellationToken ct,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 20
    ) => service.Reviews(offset, limit, ct);

    [HttpPost("messages/{id:guid}/review")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> ReviewMessage(Guid id, CancellationToken ct) => service.ReviewMessage(id, ct);

    // Makes the change of a task or an event that OpenAI suggested because of this message, or dismisses it.
    [HttpPost("messages/{id:guid}/suggestion")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> DecideSuggestion(
        Guid id,
        [FromBody] SmsSuggestionRequestDto request,
        CancellationToken ct
    ) => service.DecideSuggestion(id, request, ct);

    [HttpGet("messages/{id:guid}/delivery")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<SmsDeliveryDto>(StatusCodes.Status200OK)]
    public Task<SmsDeliveryDto> Delivery(Guid id, CancellationToken ct) => service.Delivery(id, ct);

    // ---- drafts ----

    [HttpPost("drafts")]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<SmsDraftResultDto>(StatusCodes.Status200OK)]
    public Task<SmsDraftResultDto> CreateDraft([FromBody] SmsDraftRequestDto request, CancellationToken ct) =>
        service.CreateDraft(request, ct);

    // The draft with the message it would send now and the approval of that message.
    [HttpGet("drafts/{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<SmsDraftDto>(StatusCodes.Status200OK)]
    public Task<SmsDraftDto> Draft(Guid id, CancellationToken ct) => service.Draft(id, ct);

    [HttpPut("drafts/{id:guid}")]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    [ProducesResponseType<SmsDraftResultDto>(StatusCodes.Status200OK)]
    public Task<SmsDraftResultDto> UpdateDraft(
        Guid id,
        [FromBody] SmsDraftUpdateRequestDto request,
        CancellationToken ct
    ) => service.UpdateDraft(id, request, ct);

    [HttpDelete("drafts/{id:guid}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> DeleteDraft(Guid id, CancellationToken ct) => service.DeleteDraft(id, ct);

    // Approval is the one of the preview. After any change it is another one, and then nothing is sent.
    [HttpPost("drafts/{id:guid}/send")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status409Conflict, "application/json")]
    [ProducesResponseType<SmsSendResultDto>(StatusCodes.Status200OK)]
    public Task<SmsSendResultDto> SendDraft(
        Guid id,
        [FromBody] SmsSendRequestDto request,
        CancellationToken ct
    ) => service.SendDraft(id, request, ct);

    // ---- work ----

    // Does what waits for this user now. The worker of the host does the same every few seconds.
    [HttpPost("run")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Run(CancellationToken ct) => service.Run(ct);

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
