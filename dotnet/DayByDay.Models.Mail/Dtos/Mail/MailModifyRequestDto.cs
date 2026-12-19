namespace DayByDay.Models.Mail.Dtos.Mail;

// Change up to 100 messages or one whole conversation. Read, Starred, Archived and Important set or clear
// Gmail's UNREAD, STARRED, INBOX and IMPORTANT labels. Use mail_trash for Trash.
public sealed record MailModifyRequestDto(
    string[]? MessageIds = null,
    string? ThreadId = null,
    bool? Read = null,
    bool? Starred = null,
    bool? Archived = null,
    bool? Important = null,
    string[]? AddLabelIds = null,
    string[]? RemoveLabelIds = null,
    string? ListId = null,
    string? TaskId = null,
    string? EventId = null
);
