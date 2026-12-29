namespace DayByDay.Sms.Common.Persistence.Entities;

// A message that arrived, once for each message ID of the provider. It is saved before the provider is told that it
// arrived. The text waits here encrypted with the installation key until the worker moves it to the conversation, where
// the key of the user protects it. A message that belongs to nobody keeps no text and no user.
public sealed class ReceiptEntry
{
    public const string Waiting = "waiting";
    public const string Done = "done";
    public const string Dropped = "dropped";

    public Guid Id { get; init; }
    public Guid? UserId { get; init; }
    public Guid? AssignmentId { get; init; }
    public required string Provider { get; init; }
    public required string Account { get; init; }
    public required string MessageSid { get; init; }
    public Guid? LineId { get; init; }
    public required string Sender { get; init; }

    // stop, start or help when it is a control word, or null.
    public string? Control { get; init; }
    public byte[]? Payload { get; set; }
    public int Segments { get; init; }
    public required string State { get; set; }
    public string? Outcome { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? NextAttemptUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset? FinishedUtc { get; set; }
}
