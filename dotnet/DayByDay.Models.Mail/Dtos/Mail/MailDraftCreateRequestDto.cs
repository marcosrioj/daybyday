namespace DayByDay.Models.Mail.Dtos.Mail;

// A new draft needs a subject. A reply draft names ReplyToMessageId instead, joins that conversation and
// uses "Re:" with the original subject. Its recipients default to the original sender.
public sealed record MailDraftCreateRequestDto(
    string Body,
    string? Subject = null,
    string[]? To = null,
    string[]? Cc = null,
    string[]? Bcc = null,
    string? ReplyToMessageId = null,
    MailAttachmentDto[]? Attachments = null,
    string? ListId = null,
    string? TaskId = null,
    string? EventId = null
);
