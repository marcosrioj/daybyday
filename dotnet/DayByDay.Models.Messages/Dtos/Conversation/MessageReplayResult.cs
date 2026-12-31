namespace DayByDay.Models.Messages.Dtos.Conversation;

public sealed record MessageReplayResult(
    Guid? MessageId,
    string? RemoteId,
    Guid? ReceiptId,
    Guid? ThreadId,
    string? DeliveryState,
    string? PersistedEffect,
    int? MessageVersion,
    bool NeedsReview,
    bool Known,
    bool? Kept,
    bool? Verified,
    bool ExistingConversation,
    MessageReplayChoiceDto[] Choices,
    MessageOutcomeDto[] PreviousOutcomes,
    MessageReplayStageDto[] Stages
);
