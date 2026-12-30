namespace DayByDay.Models.Messages.Dtos.Conversation;

// How the delivery of one message went.
public sealed record MessageDeliveryDto(
    Guid MessageId,
    string State,
    string? Reason,
    string? MaskedDestination,
    DateTimeOffset? NotBeforeUtc,
    DateTimeOffset? ExpiresUtc,
    MessageAttemptDto[] Attempts
);
