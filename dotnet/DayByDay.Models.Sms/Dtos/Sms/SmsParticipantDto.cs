namespace DayByDay.Models.Sms.Dtos.Sms;

// Someone the user texts about a task or an event. Name is empty when the user gave none. Consented says that the person
// agreed in writing to messages from the present service number. Responsible says that they did not and that the user
// answers for texting them. Declined says that their last word was no, so only a new consent of their own counts, and
// Suppressed that an opt-out by text holds now. Consent is the latest record.
public sealed record SmsParticipantDto(
    Guid Id,
    string Name,
    string MaskedNumber,
    string Language,
    bool Consented,
    bool Responsible,
    bool Declined,
    bool Suppressed,
    SmsConsentDto? Consent,
    int Version
);
