namespace DayByDay.Models.Messages.Dtos.Email;

// Use "/" in Name to nest a label. Visibility values follow Gmail: labelShow, labelShowIfUnread or labelHide, and show or
// hide. Colours come from its palette as #rrggbb, both or neither.
public sealed record EmailLabelCreateRequestDto(
    string Name,
    Guid? AccountId = null,
    string? LabelListVisibility = null,
    string? MessageListVisibility = null,
    string? BackgroundColor = null,
    string? TextColor = null
);
