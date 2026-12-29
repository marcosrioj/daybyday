namespace DayByDay.Models.Sms.Dtos.Sms;

// The reminder of one task, event or occurrence. DueUtc is when the next message goes out, or null when none is planned.
// Reason says why none is planned.
public sealed record SmsReminderDto(
    Guid Id,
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
