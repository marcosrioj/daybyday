namespace DayByDay.Models.Messages.Dtos.Conversation;

// Something that a message did without the user, or that waits for their decision. Kind is record or decision. MessageId is
// null once the message was deleted, and for a line from before messages were saved.
public sealed record MessageNotificationDto(
    Guid Id,
    Guid? MessageId,
    Guid? ThreadId,
    string Channel,
    string Kind,
    string? ItemKind,
    string? ItemId,
    string? ListId,
    string? Title,
    DateTimeOffset CreatedUtc,
    bool Read
);
