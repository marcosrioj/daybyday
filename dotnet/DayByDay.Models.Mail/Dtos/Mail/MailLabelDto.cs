namespace DayByDay.Models.Mail.Dtos.Mail;

// Type is system for the provider's own labels, such as INBOX or STARRED, and user for the labels the user made.
public sealed record MailLabelDto(
    string Id,
    string Name,
    string Type,
    string? LabelListVisibility,
    string? MessageListVisibility,
    string? BackgroundColor,
    string? TextColor
);
