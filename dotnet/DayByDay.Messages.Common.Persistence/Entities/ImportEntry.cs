namespace DayByDay.Messages.Common.Persistence.Entities;

// Earlier mail that a user asked to bring in. It only reads the mailbox, and page by page, so it goes on where it stopped.
public sealed class ImportEntry
{
    public const string Waiting = "waiting";
    public const string Running = "running";
    public const string Done = "done";
    public const string Cancelled = "cancelled";
    public const string Failed = "failed";

    // The parts of an import, in this order.
    public const string Messages = "messages";
    public const string Drafts = "drafts";
    public const string Records = "records";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid MailboxId { get; init; }
    public required string State { get; set; }
    public required string Phase { get; set; }
    public DateTimeOffset SinceUtc { get; set; }

    // The last look at new mail before the import began. What came after it is new mail and no earlier one. Null until then.
    public DateTimeOffset? UntilUtc { get; set; }

    // Where to go on, as text that only the provider's adapter understands.
    public string? Cursor { get; set; }
    public int Found { get; set; }
    public int Saved { get; set; }

    // Already here, left out by a rule, and no longer in the mailbox.
    public int Known { get; set; }
    public int Skipped { get; set; }
    public int Missing { get; set; }
    public int Linked { get; set; }

    // How often in a row the mailbox could not be read.
    public int Failures { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset? NextUtc { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
    public DateTimeOffset? FinishedUtc { get; set; }
}
