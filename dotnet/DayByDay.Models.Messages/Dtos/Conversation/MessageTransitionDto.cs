namespace DayByDay.Models.Messages.Dtos.Conversation;

// One status of the provider. Source is request, callback or check.
public sealed record MessageTransitionDto(
    string Status,
    string Source,
    int? ErrorCode,
    DateTimeOffset TimeUtc
);
