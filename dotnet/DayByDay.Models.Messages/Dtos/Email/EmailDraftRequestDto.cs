namespace DayByDay.Models.Messages.Dtos.Email;

// A new draft needs a subject. A draft that answers a message names it with ReplyToId, or with ReplyToRemoteId when only the
// mailbox has it, joins its conversation and takes its subject. Its recipients default to the original sender, or to
// everybody with ReplyAll. AccountId is needed when the user has several mailboxes. ItemKind and ItemId link the
// conversation to a task or an event.
public sealed record EmailDraftRequestDto(
    string Body,
    string? Subject = null,
    string[]? To = null,
    string[]? Cc = null,
    string[]? Bcc = null,
    EmailAttachmentDto[]? Attachments = null,
    Guid? ReplyToId = null,
    string? ReplyToRemoteId = null,
    bool ReplyAll = false,
    Guid? AccountId = null,
    string? ItemKind = null,
    string? ItemId = null
);
