namespace DayByDay.Models.Messages.Dtos.Email;

// Changes up to 100 messages or one whole conversation of a mailbox, by its own IDs. Read, Starred, Archived and Important
// set or clear the UNREAD, STARRED, INBOX and IMPORTANT labels. Trash has an operation of its own.
public sealed record EmailModifyRequestDto(
    Guid? AccountId = null,
    string[]? RemoteIds = null,
    string? RemoteThreadId = null,
    bool? Read = null,
    bool? Starred = null,
    bool? Archived = null,
    bool? Important = null,
    bool? Spam = null,
    string[]? AddLabelIds = null,
    string[]? RemoveLabelIds = null
);
