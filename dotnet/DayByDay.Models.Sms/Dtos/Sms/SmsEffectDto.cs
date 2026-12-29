namespace DayByDay.Models.Sms.Dtos.Sms;

// What a text did in the planner. Outcome is created or linked, suggested for a change that waits for the user, and applied or
// dismissed after that. The title and the time are the present ones, and Title is null once the record was deleted. Change is
// set only while it waits.
public sealed record SmsEffectDto(
    string Outcome,
    string ItemKind,
    string ItemId,
    string? Title,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    DateOnly? Date,
    string? Location,
    SmsChangeDto? Change
);
