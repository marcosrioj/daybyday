namespace DayByDay.Messages.Common.Persistence.Entities;

// A phone that opted out of a messaging service. It names no user, holds only a digest of the phone and stays when an
// account is removed or restored. A lifted one is kept, because a consent has to be newer than the opt-out before it.
public sealed class SuppressionEntry
{
    // A control word, a clear request in other words, or a message that the provider refused for this reason.
    public const string Stop = "stop";
    public const string Withdrawal = "withdrawal";
    public const string Refused = "provider";

    public Guid Id { get; init; }
    public required string Provider { get; init; }
    public required string ServiceSid { get; init; }
    public required string Recipient { get; init; }
    public required string Reason { get; init; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset? LiftedUtc { get; set; }
}
