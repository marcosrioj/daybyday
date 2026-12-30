namespace DayByDay.Messages.Common.Persistence.Entities;

// What one step came to for one message, and who decided it. A step that still has to happen waits here, so it is not lost when
// the process stops. It is saved as started before OpenAI is asked, so a request whose answer was lost is never made again. It
// holds codes only, and no text of the message, the instructions or the model.
public sealed class OutcomeEntry
{
    public const string Rule = "rule";
    public const string Ai = "ai";
    public const string User = "user";
    public const string Assistant = "assistant";

    public Guid MessageId { get; init; }
    public required string Stage { get; init; }
    public Guid UserId { get; init; }
    public required string Status { get; set; }
    public required string Actor { get; set; }

    // The assistant that decided it, when one did.
    public string? Agent { get; set; }
    public string? Reason { get; set; }
    public string? ItemKind { get; set; }
    public string? ItemId { get; set; }

    // The version of the instructions that OpenAI was given.
    public string? Prompt { get; set; }
    public DateTimeOffset StartedUtc { get; init; }
    public DateTimeOffset? FinishedUtc { get; set; }
}
