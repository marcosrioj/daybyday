using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// An answer in the conversation of a message, by the same account. Email is for an email only and may be left out. Preview
// asks for the message without sending it. A text message without Approval is never sent, and the answer describes it.
public sealed record MessageReplyRequestDto(
    string Text,
    EmailReplyOptionsDto? Email = null,
    string? Approval = null,
    bool Preview = false
);
