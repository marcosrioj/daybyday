using DayByDay.Models.Messages.Dtos.Conversation;

namespace DayByDay.Models.Messages.Dtos.Email;

// A message as the mailbox has it now, by the ID of the mailbox. Body is plain text. HTML is reduced to visible text and a
// long body ends with "[truncated]". MessageId is the same message here, or null when DayByDay has not saved it.
public sealed record EmailMessageDto(
    string RemoteId,
    string RemoteThreadId,
    Guid? MessageId,
    string[] LabelIds,
    string? From,
    string? To,
    string? Cc,
    string? Bcc,
    string? ReplyTo,
    string? Subject,
    DateTimeOffset? DateUtc,
    string Snippet,
    bool Unread,
    bool Starred,
    string Body,
    EmailAttachmentInfoDto[] Attachments,
    MessageOriginDto Origin
);
