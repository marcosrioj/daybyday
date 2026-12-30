namespace DayByDay.Models.Messages.Dtos.Conversation;

// A conversation. ItemKind and ItemId name the task or event that it is about, or are null. The title of a text conversation is
// the one of that record, and the title of an email conversation its subject. StartUtc and Date are the present ones, or what
// the messages told once the record was removed. Links are the tasks and events that are linked to it, for an email with the
// one that it is about, and without those that were deleted. Kind is personal for the reminders of the user and guest for a
// conversation with somebody. State is open or closed. Participant is the name of the person with whom it began, or their
// number or address without one. Only the user sees a whole number. People is everybody in the
// conversation, in the order in which they joined it. Account is the one that the conversation runs on, and null once the phone is gone. IntroducedUtc is when the
// first message went out or the person wrote first, and null while there is only a draft. ConfirmedUtc is about the time that
// the messages told. LastText is what somebody last wrote, without what they quoted.
public sealed record MessageThreadSummaryDto(
    Guid Id,
    string Channel,
    MessageAccountDto? Account,
    string Kind,
    string? ItemKind,
    string? ItemId,
    string? Title,
    bool ItemRemoved,
    DateTimeOffset? StartUtc,
    DateOnly? Date,
    MessageLinkDto[] Links,
    Guid? ParticipantId,
    string? Participant,
    MessagePersonDto[] People,
    string State,
    DateTimeOffset? IntroducedUtc,
    DateTimeOffset? ConfirmedUtc,
    bool NeedsReview,
    int Unread,
    string? LastText,
    string? LastState,
    DateTimeOffset LastUtc,
    DateTimeOffset UpdatedUtc
);
