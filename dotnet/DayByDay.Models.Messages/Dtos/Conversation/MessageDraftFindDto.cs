using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// A page of drafts: those that DayByDay saved, or those of the mailbox.
public sealed record MessageDraftFindDto(MessageDraftPageDto? Drafts, EmailDraftPageDto? Mailbox);
