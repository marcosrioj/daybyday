namespace DayByDay.Models.Messages.Dtos.Conversation;

// Links a task or event to a conversation or takes the link away.
public sealed record MessageLinkRequestDto(bool Linked);
