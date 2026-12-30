namespace DayByDay.Models.Messages.Dtos.Email;

// Only the supplied fields change. The labels of the mail service itself cannot be changed.
public sealed record EmailLabelUpdateRequestDto(
    Guid? AccountId = null,
    string? Name = null,
    string? LabelListVisibility = null,
    string? MessageListVisibility = null,
    string? BackgroundColor = null,
    string? TextColor = null
);
