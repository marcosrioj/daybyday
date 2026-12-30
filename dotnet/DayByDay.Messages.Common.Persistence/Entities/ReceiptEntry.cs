namespace DayByDay.Messages.Common.Persistence.Entities;

// A message that arrived, once for each message ID of the provider. It is saved before the provider is told that it
// arrived, and for an email before the position in the mailbox moves on. The text of an SMS waits here encrypted with the
// installation key until the worker moves it to the conversation, where the key of the user protects it. A message that
// belongs to nobody keeps no text and no user.
public sealed class ReceiptEntry
{
    public const string Waiting = "waiting";
    public const string Done = "done";
    public const string Dropped = "dropped";

    // Outcomes of an email from before its messages were kept here.
    public const string Handled = "handled";
    public const string Failed = "failed";

    public Guid Id { get; init; }
    public Guid? UserId { get; init; }
    public required string Channel { get; init; }
    public Guid? AssignmentId { get; init; }
    public Guid? MailboxId { get; init; }
    public required string Provider { get; init; }
    public required string Account { get; init; }
    public required string ExternalId { get; init; }
    public Guid? LineId { get; init; }
    public required string Sender { get; init; }

    // stop, start or help when it is a control word, or null.
    public string? Control { get; init; }
    public byte[]? Payload { get; set; }
    public int Segments { get; init; }
    public required string State { get; set; }
    public string? Outcome { get; set; }
    public string? Reason { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? NextAttemptUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset? FinishedUtc { get; set; }
}
