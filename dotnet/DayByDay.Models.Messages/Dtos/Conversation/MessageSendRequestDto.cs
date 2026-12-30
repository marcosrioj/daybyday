namespace DayByDay.Models.Messages.Dtos.Conversation;

// Sends a draft. Approval is the value of the preview that the user agreed to, and another text, recipient, file or time of
// the record has another one. A text message needs it.
public sealed record MessageSendRequestDto(string? Approval = null);
