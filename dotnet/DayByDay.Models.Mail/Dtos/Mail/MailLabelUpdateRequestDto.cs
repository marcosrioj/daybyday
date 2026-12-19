namespace DayByDay.Models.Mail.Dtos.Mail;

// Only the supplied fields change. Gmail's system labels cannot be changed.
public sealed record MailLabelUpdateRequestDto(
    string? Name = null,
    string? LabelListVisibility = null,
    string? MessageListVisibility = null,
    string? BackgroundColor = null,
    string? TextColor = null
);
