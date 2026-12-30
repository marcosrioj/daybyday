namespace DayByDay.Models.Messages.Dtos.Email;

// One file to send, from exactly one place: Text for a new UTF-8 text file, Base64 for any other new file, AttachmentId for
// a file of a task, event or question, FileId for a file of a saved email, or RemoteId with PartId for a file of a message
// that only the mailbox has. A new file needs a FileName, and its ContentType defaults from the extension. A saved file
// keeps its own of both unless they are given.
public sealed record EmailAttachmentDto(
    string? FileName = null,
    string? ContentType = null,
    string? Text = null,
    string? Base64 = null,
    string? AttachmentId = null,
    Guid? FileId = null,
    string? RemoteId = null,
    string? PartId = null
);
