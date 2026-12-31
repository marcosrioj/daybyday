namespace DayByDay.Models.Messages.Dtos.Conversation;

public sealed record MessageReplayChoiceDto(
    string Operation,
    string Value,
    string Source,
    string State,
    string? Reason
);
