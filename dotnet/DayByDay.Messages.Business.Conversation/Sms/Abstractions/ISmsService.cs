using DayByDay.Models.Messages.Dtos.Sms;

namespace DayByDay.Messages.Business.Conversation.Sms.Abstractions;

// What only text messages have: the user's phone, and what allows a text to another person.
public interface ISmsService
{
    Task<SmsStatusDto> Status(CancellationToken ct);
    Task<Guid> StartVerification(SmsVerificationRequestDto request, CancellationToken ct);
    Task<bool> ResendVerification(Guid id, CancellationToken ct);
    Task<bool> CheckVerification(Guid id, SmsVerificationCheckRequestDto request, CancellationToken ct);
    Task<bool> Disconnect(CancellationToken ct);
    Task<bool> Configure(SmsSettingsRequestDto request, CancellationToken ct);

    Task<SmsConsentDto[]> Consents(Guid participantId, CancellationToken ct);
    Task<Guid> RecordConsent(Guid participantId, SmsConsentRequestDto request, CancellationToken ct);

    // Simulation only.
    Task<bool> Simulate(SmsSimulationRequestDto request, CancellationToken ct);
}
