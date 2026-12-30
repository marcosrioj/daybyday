namespace DayByDay.Models.Messages.Dtos.Conversation;

// One more task or event that the user linked to a conversation, with the title and the time that it has now. Date is the
// due date of a task or the first day of an all-day event.
public sealed record MessageLinkDto(
    string ItemKind,
    string ItemId,
    string Title,
    DateTimeOffset? StartUtc,
    DateOnly? Date
);
