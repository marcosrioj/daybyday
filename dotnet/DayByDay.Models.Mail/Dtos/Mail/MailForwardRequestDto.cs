namespace DayByDay.Models.Mail.Dtos.Mail;

// Forward a message with an optional note. IncludeAttachments copies the original files.
// Supply either listId with taskId or eventId to link the message to one planning record.
public sealed record MailForwardRequestDto(
    string MessageId,
    string[] To,
    string Body = "",
    string[]? Cc = null,
    string[]? Bcc = null,
    bool IncludeAttachments = true,
    MailAttachmentDto[]? Attachments = null,
    string? ListId = null,
    string? TaskId = null,
    string? EventId = null
);
