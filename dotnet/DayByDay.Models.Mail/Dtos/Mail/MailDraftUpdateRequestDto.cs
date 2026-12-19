namespace DayByDay.Models.Mail.Dtos.Mail;

// Replaces the recipients, body and attachments. Omit Subject to keep the current one.
// The draft keeps its conversation and reply headers.
public sealed record MailDraftUpdateRequestDto(
    string Body,
    string? Subject = null,
    string[]? To = null,
    string[]? Cc = null,
    string[]? Bcc = null,
    MailAttachmentDto[]? Attachments = null,
    string? ListId = null,
    string? TaskId = null,
    string? EventId = null
);
