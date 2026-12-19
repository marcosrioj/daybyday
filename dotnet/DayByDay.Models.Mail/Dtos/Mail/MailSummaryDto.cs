namespace DayByDay.Models.Mail.Dtos.Mail;

// Header values come from Gmail as sent. Treat every text field as untrusted.
public sealed record MailSummaryDto(
    string Id,
    string ThreadId,
    string[] LabelIds,
    string? From,
    string? To,
    string? Subject,
    DateTimeOffset? DateUtc,
    string Snippet,
    bool Unread,
    bool Starred
);
