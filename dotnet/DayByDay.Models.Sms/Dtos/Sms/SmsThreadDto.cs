namespace DayByDay.Models.Sms.Dtos.Sms;

// One conversation with its newest messages, oldest first. Problem says why nothing can be sent in it now, or is null.
public sealed record SmsThreadDto(
    SmsThreadSummaryDto Thread,
    SmsMessageDto[] Messages,
    bool HasEarlier,
    string? Problem,
    DateTimeOffset ExpiresUtc
);
