namespace DayByDay.Models.Sms.Dtos.Sms;

// Someone the user shares appointments with. Consented says whether messages to them are allowed now: a written consent for
// the present service number, and no opt-out after it.
public sealed record SmsParticipantDto(
    Guid Id,
    string Name,
    string MaskedNumber,
    string Language,
    bool Consented,
    bool Suppressed,
    SmsConsentDto? Consent,
    int Version
);
