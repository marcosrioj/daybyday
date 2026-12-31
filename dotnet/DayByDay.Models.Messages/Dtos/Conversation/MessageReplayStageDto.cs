namespace DayByDay.Models.Messages.Dtos.Conversation;

public sealed record MessageReplayStageDto(
    string Stage,
    string Status,
    string? Reason,
    string Actor,
    DateTimeOffset StartedUtc,
    DateTimeOffset FinishedUtc,
    bool Eligible,
    string Validation,
    bool ModelCalled,
    string? Model,
    string? Reasoning,
    string? PromptVersion,
    string? ProposedEffect,
    string? Effect,
    string? ItemKind,
    string? ItemId,
    string? CurrentVersion,
    Guid? TargetThreadId,
    string? DuplicateMatch,
    bool Performed
);
