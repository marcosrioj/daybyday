namespace DayByDay.Models.Sms.Dtos.Sms;

// One conversation with its newest messages, oldest first. Number is the whole number of the person, which only the user gets
// and no assistant. Problem says why nothing can be sent in it now, or is null.
public sealed record SmsThreadDto(
    SmsThreadSummaryDto Thread,
    SmsMessageDto[] Messages,
    bool HasEarlier,
    string? Number,
    string? Problem,
    DateTimeOffset ExpiresUtc
);
