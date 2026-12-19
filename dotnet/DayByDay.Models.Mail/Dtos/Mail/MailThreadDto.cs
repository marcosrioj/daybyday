namespace DayByDay.Models.Mail.Dtos.Mail;

// Messages holds the newest messages in date order. Read the earlier ones by ID with mail_get.
public sealed record MailThreadDto(
    string Id,
    int MessageCount,
    MailMessageDto[] Messages,
    string[] EarlierMessageIds
);
