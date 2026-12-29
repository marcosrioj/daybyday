namespace DayByDay.Models.Sms.Dtos.Sms;

// How the delivery of one message went.
public sealed record SmsDeliveryDto(
    Guid MessageId,
    string State,
    string? Reason,
    string? MaskedDestination,
    DateTimeOffset? NotBeforeUtc,
    DateTimeOffset? ExpiresUtc,
    SmsAttemptDto[] Attempts
);
