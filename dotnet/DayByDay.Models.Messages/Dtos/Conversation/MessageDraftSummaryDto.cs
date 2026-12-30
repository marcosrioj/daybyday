namespace DayByDay.Models.Messages.Dtos.Conversation;

// Subject is null for a text message. Recipient is the name or the address of the first person that the draft is for.
public sealed record MessageDraftSummaryDto(
    Guid Id,
    Guid ThreadId,
    string Channel,
    MessageAccountDto? Account,
    string? Subject,
    string? Recipient,
    string Text,
    bool NeedsReview,
    int Version,
    DateTimeOffset UpdatedUtc
);
