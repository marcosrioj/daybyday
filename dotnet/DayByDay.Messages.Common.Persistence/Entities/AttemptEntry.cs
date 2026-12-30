namespace DayByDay.Messages.Common.Persistence.Entities;

// One request to the provider, saved before it is made. Reference is random, and the status address of a text names it. An
// email is found again by the ID of its message, which is in a header.
public sealed class AttemptEntry
{
    // Saved, and nothing is known about the answer.
    public const string Created = "created";

    // The provider did not take it, which is certain.
    public const string Rejected = "rejected";

    // The answer was lost. The message may have been sent.
    public const string Unknown = "unknown";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid DispatchId { get; init; }
    public required string Reference { get; init; }
    public required string Provider { get; init; }
    public required string Account { get; init; }
    public string? ExternalId { get; set; }
    public required string Status { get; set; }
    public int? ErrorCode { get; set; }
    public bool Conflicted { get; set; }

    // What the budget keeps for it, in millionths of the currency, until the provider's price is known.
    public long OutboundMicros { get; init; }
    public long CarrierMicros { get; init; }
    public bool Settled { get; set; }
    public int Checks { get; set; }
    public DateTimeOffset? NextCheckUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
