namespace DayByDay.Models.Mail.Dtos.Mail;

// Trashed true moves one message or conversation to Trash. False restores it. Gmail empties Trash after
// 30 days. DayByDay never deletes mail permanently.
public sealed record MailTrashRequestDto(
    bool Trashed,
    string? MessageId = null,
    string? ThreadId = null,
    string? ListId = null,
    string? TaskId = null,
    string? EventId = null
);
