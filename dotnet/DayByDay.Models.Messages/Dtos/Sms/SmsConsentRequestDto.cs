namespace DayByDay.Models.Messages.Dtos.Sms;

// How and when a participant agreed in writing to messages about their appointments, or withdrew. Method is form, email or
// message, and also spoken for a withdrawal. Evidence says where the record is, such as the name of the signed form.
public sealed record SmsConsentRequestDto(
    bool Granted,
    string Method,
    DateTimeOffset ObtainedUtc,
    string Evidence,
    string NoticeVersion
);
