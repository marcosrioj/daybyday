namespace DayByDay.Models.Mail.Dtos.Mail;

// Reply in the original conversation. Recipients come from the original message: Reply-To or the sender,
// plus its other To and Cc addresses with ReplyAll. Cc and Bcc add more. Quote appends the original text.
// Supply either listId with taskId or eventId to link the reply to one planning record.
public sealed record MailReplyRequestDto(
    string MessageId,
    string Body,
    bool ReplyAll = false,
    bool Quote = true,
    string[]? Cc = null,
    string[]? Bcc = null,
    MailAttachmentDto[]? Attachments = null,
    string? ListId = null,
    string? TaskId = null,
    string? EventId = null
);
