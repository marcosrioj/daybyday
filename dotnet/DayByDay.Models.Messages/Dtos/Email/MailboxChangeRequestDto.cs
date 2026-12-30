namespace DayByDay.Models.Messages.Dtos.Email;

// A deliberate change of one email in the mailbox itself, for example from its page here. A field that is left out stays.
public sealed record MailboxChangeRequestDto(
    bool? Read = null,
    bool? Starred = null,
    bool? Archived = null,
    bool? Spam = null,
    bool? Trashed = null
);
