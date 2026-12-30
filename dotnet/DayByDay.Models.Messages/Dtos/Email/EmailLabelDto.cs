namespace DayByDay.Models.Messages.Dtos.Email;

// Type is system for the provider's own labels, such as INBOX or STARRED, and user for the labels the user made.
public sealed record EmailLabelDto(
    string Id,
    string Name,
    string Type,
    string? LabelListVisibility,
    string? MessageListVisibility,
    string? BackgroundColor,
    string? TextColor
);
