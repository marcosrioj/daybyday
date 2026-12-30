using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// What a search found: conversations that DayByDay saved, or messages of the mailbox.
public sealed record MessageSearchResultDto(MessageThreadPageDto? History, EmailSearchPageDto? Mailbox);
