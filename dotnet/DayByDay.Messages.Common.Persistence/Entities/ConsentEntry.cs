namespace DayByDay.Messages.Common.Persistence.Entities;

// A record of one consent or its withdrawal. For the purpose responsibility it is the user who answers for texting people
// who did not agree. Rows are added and never changed, except that a new key of the user encrypts the evidence again. The
// latest row for a recipient, a number and a purpose says what holds.
public sealed class ConsentEntry
{
    public const string Web = "web";
    public const string Form = "form";
    public const string Email = "email";
    public const string Message = "message";
    public const string Reply = "reply";

    // For a withdrawal only. An agreement is always in writing.
    public const string Spoken = "spoken";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid? ParticipantId { get; init; }
    public required string Recipient { get; init; }

    // The sender that the consent names. Null for the one-time code, which another service of the provider sends.
    public Guid? LineId { get; init; }
    public int Generation { get; init; }
    public required string Purpose { get; init; }
    public bool Granted { get; init; }
    public required string Method { get; init; }
    public string? Evidence { get; set; }
    public required string Notice { get; init; }
    public DateTimeOffset ObtainedUtc { get; init; }
    public DateTimeOffset RecordedUtc { get; init; }
}
