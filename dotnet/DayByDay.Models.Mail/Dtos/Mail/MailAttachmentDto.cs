namespace DayByDay.Models.Mail.Dtos.Mail;

// One file to send, from exactly one place: Text for a new UTF-8 text file, Base64 for any other new file, AttachmentId
// for a file of a task, event or question, or MessageId with PartId for a file of a message in the mailbox.
// A new file needs a FileName, and its ContentType defaults from the extension. A saved file keeps its own of both
// unless they are given.
public sealed record MailAttachmentDto(
    string? FileName = null,
    string? ContentType = null,
    string? Text = null,
    string? Base64 = null,
    string? AttachmentId = null,
    string? MessageId = null,
    string? PartId = null
);
