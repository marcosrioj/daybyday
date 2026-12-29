namespace DayByDay.Sms.Common.Persistence.Entities;

// A short code that one message carries. It works once, for one phone, one role, one conversation and one kind of answer,
// until it expires. Only a digest is stored.
public sealed class CodeEntry
{
    // DONE and SNOOZE on the owner's phone.
    public const string Item = "item";

    // CONFIRM and ASK on the participant's phone.
    public const string Invite = "invite";

    // REPLY on the owner's phone.
    public const string Answer = "answer";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid AssignmentId { get; init; }
    public required string Digest { get; init; }
    public required string Sender { get; init; }
    public required string Role { get; init; }
    public required string Action { get; init; }
    public Guid ConversationId { get; init; }
    public Guid MessageId { get; init; }
    public required string ItemVersion { get; init; }
    public required string Facts { get; init; }
    public DateTimeOffset ExpiresUtc { get; init; }
    public DateTimeOffset? UsedUtc { get; set; }

    // The receipt that used it, so that the same message can finish after an interruption and no other one can.
    public Guid? UsedBy { get; set; }
    public DateTimeOffset? RevokedUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
}
