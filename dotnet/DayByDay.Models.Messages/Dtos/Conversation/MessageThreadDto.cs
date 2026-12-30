namespace DayByDay.Models.Messages.Dtos.Conversation;

// One conversation with its newest messages, oldest first. Number is the whole number of the person in a text conversation,
// which only the user gets and no assistant. Problem says why nothing can be sent in it now, or is null.
public sealed record MessageThreadDto(
    MessageThreadSummaryDto Thread,
    MessageDto[] Messages,
    bool HasEarlier,
    string? Number,
    string? Problem,
    DateTimeOffset ExpiresUtc
);
