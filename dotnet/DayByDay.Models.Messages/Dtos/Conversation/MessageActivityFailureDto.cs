namespace DayByDay.Models.Messages.Dtos.Conversation;

// Reason is the stable code of what went wrong. MessageId names the message, which is still here to read. An email that
// failed before DayByDay kept messages has none, and Link opens it in the mailbox.
public sealed record MessageActivityFailureDto(
    Guid? MessageId,
    Guid? ThreadId,
    string Channel,
    Guid? AccountId,
    string Stage,
    string Status,
    string Reason,
    string? Link,
    DateTimeOffset TimeUtc
);
