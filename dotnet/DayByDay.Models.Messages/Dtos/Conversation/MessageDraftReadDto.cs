using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// One draft. Draft is the one that DayByDay saved, with the message it would send and its approval. Mailbox is one as the
// mailbox has it now.
public sealed record MessageDraftReadDto(MessageDraftDto? Draft, EmailDraftDto? Mailbox);
