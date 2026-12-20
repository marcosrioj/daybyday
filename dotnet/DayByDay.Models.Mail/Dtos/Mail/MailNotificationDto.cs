namespace DayByDay.Models.Mail.Dtos.Mail;

public sealed record MailNotificationDto(
    Guid Id,
    string Kind,
    string Title,
    string RecordId,
    string? ListId,
    DateTimeOffset CreatedUtc,
    bool Read
);
