namespace DayByDay.Models.Messages.Dtos.Email;

// Replaces the recipients, text and files of a draft. Without Subject it keeps its own, and without Attachments its files.
// An empty list takes the files away. The draft stays in its conversation. Version is the one that was read, or 0 for a draft
// that only the mailbox has.
public sealed record EmailDraftUpdateRequestDto(
    int Version,
    string Body,
    string? Subject = null,
    string[]? To = null,
    string[]? Cc = null,
    string[]? Bcc = null,
    EmailAttachmentDto[]? Attachments = null
);
