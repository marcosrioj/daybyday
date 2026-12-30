namespace DayByDay.Models.Messages.Dtos.Email;

// A new email. AccountId is needed when the user has several mailboxes. ItemKind and ItemId link the new conversation to a
// task or an event. See EmailLimits for the count and size of the files.
public sealed record EmailSendRequestDto(
    string[] To,
    string Subject,
    string Body,
    string[]? Cc = null,
    string[]? Bcc = null,
    EmailAttachmentDto[]? Attachments = null,
    Guid? AccountId = null,
    string? ItemKind = null,
    string? ItemId = null
);
