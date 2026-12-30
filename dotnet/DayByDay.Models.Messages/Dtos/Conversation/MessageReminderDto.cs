namespace DayByDay.Models.Messages.Dtos.Conversation;

// The reminder of one task, event or occurrence. DueUtc is when the next message goes out, or null when none is planned.
// Reason says why none is planned. AccountId is the mailbox that a reminder by email goes to.
public sealed record MessageReminderDto(
    Guid Id,
    string Channel,
    Guid? AccountId,
    string ItemKind,
    string ItemId,
    string Title,
    int LeadMinutes,
    bool OwnLead,
    DateTimeOffset? DueUtc,
    DateTimeOffset? SnoozedUtc,
    string? Reason,
    string? LastState
);
