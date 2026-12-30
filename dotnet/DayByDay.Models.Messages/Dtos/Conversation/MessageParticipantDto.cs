using DayByDay.Models.Messages.Dtos.Sms;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// Someone the user texts, or who texted the user. Name is empty when nobody gave one. Label is what stands for them: the name,
// or the number of somebody without one, which only the user sees in full. Consented says that the person agreed in writing to
// messages from the present service number. Responsible says that they did not and that the user answers for texting them.
// Declined says that their last word was no, so only a new consent of their own counts, and Suppressed that an opt-out by text
// holds now. Blocked says that nothing they write is kept. Consent is the latest record.
public sealed record MessageParticipantDto(
    Guid Id,
    string Channel,
    string Name,
    string Label,
    string MaskedNumber,
    string Language,
    bool Consented,
    bool Responsible,
    bool Declined,
    bool Suppressed,
    bool Blocked,
    SmsConsentDto? Consent,
    int Version
);
