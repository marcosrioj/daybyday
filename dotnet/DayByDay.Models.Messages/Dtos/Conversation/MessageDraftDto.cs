namespace DayByDay.Models.Messages.Dtos.Conversation;

// A saved draft with the words that its owner wrote, and the message it would send now with its approval.
public sealed record MessageDraftDto(
    Guid Id,
    Guid ThreadId,
    string Text,
    bool IncludeTitle,
    int Version,
    DateTimeOffset UpdatedUtc,
    MessagePreviewResultDto Preview
);
