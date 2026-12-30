namespace DayByDay.Models.Messages.Dtos.Sms;

// A phone that waits for its one-time code. SimulatedCode is the code to type in simulation, where no message arrives.
public sealed record SmsVerificationDto(
    Guid Id,
    string MaskedNumber,
    DateTimeOffset ExpiresUtc,
    DateTimeOffset ResendUtc,
    int ChecksLeft,
    string? SimulatedCode
);
