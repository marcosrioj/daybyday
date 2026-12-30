namespace DayByDay.Models.Messages.Dtos.Conversation;

// What became of a message. State is draft when nothing was sent, because the caller asked for a preview or an approval is
// missing. Pending means that DayByDay sends it next. Unknown means that the answer of the provider was lost: DayByDay
// looks for the message and never sends it again, and neither should anybody else. Reason is a stable code or null. Message
// is what goes out, and is null when the caller may not read this channel.
public sealed record MessageSendResultDto(
    Guid? MessageId,
    Guid? ThreadId,
    string State,
    string? Reason,
    MessagePreviewResultDto? Message
);
