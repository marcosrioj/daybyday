namespace DayByDay.Models.Mail.Dtos.Mail;

// Use "/" in Name to nest a label. Visibility values follow Gmail: labelShow, labelShowIfUnread or labelHide,
// and show or hide. Colours come from Gmail's palette as #rrggbb, both or neither.
public sealed record MailLabelCreateRequestDto(
    string Name,
    string? LabelListVisibility = null,
    string? MessageListVisibility = null,
    string? BackgroundColor = null,
    string? TextColor = null
);
