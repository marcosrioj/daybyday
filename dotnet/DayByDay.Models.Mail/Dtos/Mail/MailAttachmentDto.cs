namespace DayByDay.Models.Mail.Dtos.Mail;

// Supply Text for a UTF-8 text file or Base64 for any other file, never both.
// ContentType defaults from the file name extension.
public sealed record MailAttachmentDto(
    string FileName,
    string? ContentType = null,
    string? Text = null,
    string? Base64 = null
);
