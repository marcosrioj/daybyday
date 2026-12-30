namespace DayByDay.Models.Messages.Dtos.Conversation;

// What a message did in the planner. Outcome is created or linked, offered for a new record and suggested for a change that
// wait for the user, and applied or dismissed after that. The title and the time are the present ones, and Title is null
// once the record was deleted. An offer has no record yet, so its ID is null and Offer says what would be added. Change is
// set only while a suggestion waits.
public sealed record MessageEffectDto(
    string Outcome,
    string? ItemKind,
    string? ItemId,
    string? Title,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    DateOnly? Date,
    string? Location,
    MessageChangeDto? Change,
    MessageOfferDto? Offer = null
);
