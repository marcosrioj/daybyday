namespace DayByDay.Messages.Common.Persistence.Entities;

// The order to send one message, saved in the same transaction as the message. Key names what is sent once, such as one
// round of one reminder, so the same thing is never ordered twice. A worker claims it before it sends.
public sealed class DispatchEntry
{
    public const string Queued = "queued";

    // A worker is deciding about it. It can still be cancelled.
    public const string Claimed = "claimed";

    // An attempt is saved and the provider is being asked. Only the result of that attempt changes it now.
    public const string Sending = "sending";
    public const string Done = "done";

    // The same ID as the message.
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string Key { get; init; }

    // The consent that has to cover it, and the kind of use that the registration of the number has to cover.
    public required string Purpose { get; init; }
    public required string Use { get; init; }
    public required string Provider { get; init; }
    public Guid? AssignmentId { get; init; }
    public Guid? MailboxId { get; init; }

    // The phone it goes to, encrypted, and its digest. Both stay as they were when the message was approved. An email has its
    // addresses in the email, and Destination is the digest of the exact bytes that were approved.
    public required string Recipient { get; set; }
    public required string Destination { get; init; }

    // What the item said when the message was written, as in the conversation. Empty for a message about no item.
    public required string Facts { get; init; }
    public required string State { get; set; }
    public DateTimeOffset NotBeforeUtc { get; set; }
    public DateTimeOffset ExpiresUtc { get; init; }
    public int Attempts { get; set; }
    public Guid? ClaimId { get; set; }
    public DateTimeOffset? ClaimedUntilUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
}
