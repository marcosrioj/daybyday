namespace DayByDay.Models.Messages.Dtos.Settings;

// One thing that OpenAI can do. Choice is what the user saved in this scope, or null when it follows the wider one: on or
// off, and for creation off, review or automatic. Value is what counts, and Origin the scope it comes from: default,
// personal, channel or account. State is enabled, disabled, paused, permission, unavailable or blocked, and Reason says why
// it does not do what was chosen.
public sealed record MessageAiOperationDto(
    string Operation,
    string? Choice,
    string Value,
    string Origin,
    string State,
    string? Reason
);
