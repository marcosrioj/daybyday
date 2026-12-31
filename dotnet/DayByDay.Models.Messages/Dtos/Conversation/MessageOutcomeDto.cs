namespace DayByDay.Models.Messages.Dtos.Conversation;

// What one step of a message came to. Stage is intake, reply, sorting or review. Actor is rule, ai, user or assistant, and
// Agent names the assistant. Reason is a stable code, or null when the status says enough. FinishedUtc is null while the
// answer of OpenAI is missing.
public sealed record MessageOutcomeDto(
    string Stage,
    string Status,
    string Actor,
    string? Agent,
    string? Reason,
    string? ItemKind,
    string? ItemId,
    DateTimeOffset StartedUtc,
    DateTimeOffset? FinishedUtc
)
{
    public string? PromptVersion { get; init; }
}
