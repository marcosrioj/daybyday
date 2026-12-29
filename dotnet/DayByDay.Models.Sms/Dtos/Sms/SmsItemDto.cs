namespace DayByDay.Models.Sms.Dtos.Sms;

// What text messages know about one task, event or occurrence. Problem says why a reminder is not possible, or is null. Its
// conversations have a list of their own.
public sealed record SmsItemDto(
    string ItemKind,
    string ItemId,
    string Title,
    DateTimeOffset? StartUtc,
    DateOnly? Date,
    string? Problem,
    SmsReminderDto? Reminder
);
