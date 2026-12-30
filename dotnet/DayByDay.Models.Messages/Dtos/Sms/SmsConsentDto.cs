namespace DayByDay.Models.Messages.Dtos.Sms;

// One record of consent, or of its withdrawal. Records are added and never changed.
public sealed record SmsConsentDto(
    Guid Id,
    string Purpose,
    bool Granted,
    string Method,
    string? Evidence,
    string NoticeVersion,
    DateTimeOffset ObtainedUtc,
    DateTimeOffset RecordedUtc
);
