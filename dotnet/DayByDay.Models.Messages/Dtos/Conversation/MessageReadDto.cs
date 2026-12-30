using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// One message. Message is the one that DayByDay saved, with what became of it. Mailbox is one as the mailbox has it now.
public sealed record MessageReadDto(MessageDto? Message, EmailMessageDto? Mailbox);
