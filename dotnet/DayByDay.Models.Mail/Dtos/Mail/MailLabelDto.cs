namespace DayByDay.Models.Mail.Dtos.Mail;

// Type is system for Gmail's own labels, such as INBOX or STARRED, and user for the owner's labels.
public sealed record MailLabelDto(
    string Id,
    string Name,
    string Type,
    string? LabelListVisibility,
    string? MessageListVisibility,
    string? BackgroundColor,
    string? TextColor
);
