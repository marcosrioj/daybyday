namespace DayByDay.Models.Mail.Dtos.Mail;

// Body is plain text. HTML is reduced to visible text and long bodies end with "[truncated]". A task or an event made
// from the message names it with the same Provider and ExternalId, which is its Message-ID.
public sealed record MailMessageDto(
    string Id,
    string ThreadId,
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
    MailAttachmentInfoDto[] Attachments,
    string Provider,
    string ExternalId
);
