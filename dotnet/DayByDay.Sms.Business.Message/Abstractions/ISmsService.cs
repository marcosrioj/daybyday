using DayByDay.Models.Sms.Dtos.Sms;

namespace DayByDay.Sms.Business.Message.Abstractions;

// Text messages of one user: their phone, their participants and their conversations.
public interface ISmsService
{
    Task<SmsStatusDto> Status(CancellationToken ct);
    Task<Guid> StartVerification(SmsVerificationRequestDto request, CancellationToken ct);
    Task<bool> ResendVerification(Guid id, CancellationToken ct);
    Task<bool> CheckVerification(Guid id, SmsVerificationCheckRequestDto request, CancellationToken ct);
    Task<bool> Disconnect(CancellationToken ct);
    Task<bool> Configure(SmsSettingsRequestDto request, CancellationToken ct);

    Task<SmsItemDto> Item(string itemKind, string itemId, CancellationToken ct);
    Task<bool> SetReminder(
        string itemKind,
        string itemId,
        SmsReminderRequestDto request,
        CancellationToken ct
    );
    Task<SmsPreviewResultDto> Preview(SmsPreviewRequestDto request, CancellationToken ct);

    Task<bool> UpdateParticipant(Guid id, SmsParticipantUpdateRequestDto request, CancellationToken ct);
    Task<bool> RemoveParticipant(Guid id, CancellationToken ct);
    Task<bool> BlockParticipant(Guid id, SmsBlockRequestDto request, CancellationToken ct);
    Task<SmsConsentDto[]> Consents(Guid participantId, CancellationToken ct);
    Task<Guid> RecordConsent(Guid participantId, SmsConsentRequestDto request, CancellationToken ct);

    Task<SmsThreadPageDto> Threads(SmsThreadQueryDto query, CancellationToken ct);
    Task<SmsThreadDto> Thread(Guid id, CancellationToken ct);
    Task<bool> ChangeThread(Guid id, SmsThreadChangeRequestDto request, CancellationToken ct);
    Task<bool> LinkThread(
        Guid id,
        string itemKind,
        string itemId,
        SmsLinkRequestDto request,
        CancellationToken ct
    );
    Task<SmsSendResultDto> Reply(Guid id, SmsReplyRequestDto request, CancellationToken ct);
    Task<SmsReviewPageDto> Reviews(int offset, int limit, CancellationToken ct);
    Task<bool> ReviewMessage(Guid id, CancellationToken ct);
    Task<bool> DecideSuggestion(Guid messageId, SmsSuggestionRequestDto request, CancellationToken ct);
    Task<SmsDeliveryDto> Delivery(Guid messageId, CancellationToken ct);

    Task<SmsDraftResultDto> CreateDraft(SmsDraftRequestDto request, CancellationToken ct);
    Task<SmsDraftDto> Draft(Guid id, CancellationToken ct);
    Task<SmsDraftResultDto> UpdateDraft(Guid id, SmsDraftUpdateRequestDto request, CancellationToken ct);
    Task<bool> DeleteDraft(Guid id, CancellationToken ct);
    Task<SmsSendResultDto> SendDraft(Guid id, SmsSendRequestDto request, CancellationToken ct);

    // Does what waits for this user now instead of with the next run of the worker.
    Task<bool> Run(CancellationToken ct);

    // Simulation only.
    Task<bool> Simulate(SmsSimulationRequestDto request, CancellationToken ct);
}
