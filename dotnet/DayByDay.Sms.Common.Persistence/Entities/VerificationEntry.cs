namespace DayByDay.Sms.Common.Persistence.Entities;

// One request to prove that a user holds a phone. The one-time code is never here: the provider makes and checks it.
public sealed class VerificationEntry
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Failed = "failed";
    public const string Expired = "expired";
    public const string Replaced = "replaced";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string Provider { get; init; }
    public required string Number { get; set; }
    public required string Digest { get; init; }

    // The provider's ID of the verification.
    public string? Reference { get; set; }
    public required string State { get; set; }
    public int Checks { get; set; }
    public int Sends { get; set; }
    public DateTimeOffset SentUtc { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset? FinishedUtc { get; set; }
}
