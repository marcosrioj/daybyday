namespace DayByDay.Models.Messages.Dtos.Email;

// Trashed true moves one message or conversation of the mailbox to Trash, and false restores it. Gmail empties Trash after 30
// days. DayByDay never deletes mail there for good.
public sealed record EmailTrashRequestDto(
    bool Trashed,
    Guid? AccountId = null,
    string? RemoteId = null,
    string? RemoteThreadId = null
);
