namespace DayByDay.Models.Mail.Dtos.Mail;

// Sends or deletes one draft. Supply either listId with taskId or eventId to link the action to a record.
public sealed record MailDraftActionRequestDto(
    string DraftId,
    string? ListId = null,
    string? TaskId = null,
    string? EventId = null
);
