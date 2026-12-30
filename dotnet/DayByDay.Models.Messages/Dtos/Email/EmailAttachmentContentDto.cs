namespace DayByDay.Models.Messages.Dtos.Email;

// Text holds UTF-8 text files. Base64 holds standard base64 for any other file. Exactly one is set.
public sealed record EmailAttachmentContentDto(
    string FileName,
    string ContentType,
    long Size,
    string? Text,
    string? Base64
);
