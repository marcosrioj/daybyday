namespace DayByDay.Models.Mail.Dtos.Mail;

// Supply either listId with taskId or eventId to link the message to one planning record.
public sealed record MailSendRequestDto(
    string[] To,
    string Subject,
    string Body,
    string[]? Cc = null,
    string[]? Bcc = null,
    string? ListId = null,
    string? TaskId = null,
    string? EventId = null
);
