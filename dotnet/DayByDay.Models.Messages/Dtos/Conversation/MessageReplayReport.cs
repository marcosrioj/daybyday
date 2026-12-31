namespace DayByDay.Models.Messages.Dtos.Conversation;

public sealed record MessageReplayReport(
    Guid AccountId,
    string Channel,
    string Provider,
    Guid? InteractionId,
    int Selected,
    int Failed,
    int Skipped,
    int ModelCalls,
    int Actions,
    int Created,
    int PendingReview,
    string? NextPageToken,
    MessageReplayResult[] Items
);
