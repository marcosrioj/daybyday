namespace DayByDay.Models.Sms.Dtos.Sms;

// A conversation about exactly one task or event. Kind is personal for the user's own phone and guest for a participant.
// State is open or closed.
public sealed record SmsThreadSummaryDto(
    Guid Id,
    string Kind,
    string ItemKind,
    string ItemId,
    string Title,
    DateTimeOffset? StartUtc,
    Guid? ParticipantId,
    string? Participant,
    string State,
    DateTimeOffset? ConfirmedUtc,
    bool NeedsReview,
    int Unread,
    string? LastText,
    string? LastState,
    DateTimeOffset UpdatedUtc
);
