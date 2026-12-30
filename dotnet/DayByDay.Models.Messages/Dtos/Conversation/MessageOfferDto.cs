namespace DayByDay.Models.Messages.Dtos.Conversation;

// A task or an event that a message would add. Zone is the one in which its times were understood.
public sealed record MessageOfferDto(
    string Title,
    string Notes,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    DateOnly? Date,
    string? Location,
    string Zone
);
