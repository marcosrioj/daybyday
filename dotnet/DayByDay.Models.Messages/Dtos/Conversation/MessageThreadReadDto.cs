using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// One conversation. Conversation is the one that DayByDay saved, and Mailbox one as the mailbox has it now.
public sealed record MessageThreadReadDto(MessageThreadDto? Conversation, EmailThreadDto? Mailbox);
