namespace DayByDay.Models.Messages.Dtos.Conversation;

public sealed record MessageReplayRequestDto(
    Guid AccountId,
    string Channel,
    Guid[]? MessageIds = null,
    string[]? RemoteIds = null,
    int? Limit = null,
    string? PageToken = null
);
