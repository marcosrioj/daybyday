namespace DayByDay.Models.Messages.Dtos.Conversation;

// One request to the provider. Conflicted says that the provider reported two different ends.
public sealed record MessageAttemptDto(
    string State,
    int? ErrorCode,
    bool Conflicted,
    DateTimeOffset CreatedUtc,
    MessageTransitionDto[] Transitions
);
