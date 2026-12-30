namespace DayByDay.Models.Messages.Dtos.Conversation;

// What messages know about one task, event or occurrence. Problem says why a reminder by text message is not possible, or is
// null, and EmailProblem the same for email. Its conversations have a list of their own.
public sealed record MessageRecordDto(
    string ItemKind,
    string ItemId,
    string Title,
    DateTimeOffset? StartUtc,
    DateOnly? Date,
    string? Problem,
    string? EmailProblem,
    MessageReminderDto[] Reminders
);
