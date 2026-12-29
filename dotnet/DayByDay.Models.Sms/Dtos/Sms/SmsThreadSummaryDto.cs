namespace DayByDay.Models.Sms.Dtos.Sms;

// A conversation with the task or event with which it began and the others that are linked to it. One that began with a text
// about none of them has no ItemKind, ItemId and Title. Kind is personal for the user's own phone and guest for a
// participant. State is open or closed. Title, StartUtc and Date are the present ones, or what the messages told once the
// item was removed. Links leaves out what was deleted. Participant is the name of the person, or their number without one,
// which only the user sees in full. IntroducedUtc is when the first message went out or the person wrote first, and null
// while there is only a draft. ConfirmedUtc is about the time that the messages told.
public sealed record SmsThreadSummaryDto(
    Guid Id,
    string Kind,
    string? ItemKind,
    string? ItemId,
    string? Title,
    bool ItemRemoved,
    DateTimeOffset? StartUtc,
    DateOnly? Date,
    SmsLinkDto[] Links,
    Guid? ParticipantId,
    string? Participant,
    string State,
    DateTimeOffset? IntroducedUtc,
    DateTimeOffset? ConfirmedUtc,
    bool NeedsReview,
    int Unread,
    string? LastText,
    string? LastState,
    DateTimeOffset UpdatedUtc
);
