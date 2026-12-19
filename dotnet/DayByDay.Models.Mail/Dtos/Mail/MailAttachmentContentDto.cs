namespace DayByDay.Models.Mail.Dtos.Mail;

// Text holds UTF-8 text files. Base64 holds standard base64 for any other file. Exactly one is set.
public sealed record MailAttachmentContentDto(
    string MessageId,
    string PartId,
    string FileName,
    string ContentType,
    long Size,
    string? Text,
    string? Base64
);
