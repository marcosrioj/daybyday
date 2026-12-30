namespace DayByDay.Models.Messages.Dtos.Conversation;

public sealed record MessageActivityCountDto(
    string Channel,
    Guid? AccountId,
    string Stage,
    string Status,
    string Actor,
    int Count
);
