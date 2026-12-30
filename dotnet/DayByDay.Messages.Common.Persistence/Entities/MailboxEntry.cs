namespace DayByDay.Messages.Common.Persistence.Entities;

// A mailbox that a user connected. What it holds stays at the provider. This row says what DayByDay may take from it and how
// far it has read. Connecting the same address again finds the same row.
public sealed class MailboxEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string Provider { get; init; }

    // In lower case, and not encrypted: the connection in the security module says it as well.
    public required string Address { get; init; }

    // When the user agreed that the content of new messages is kept here, and the notice they saw. Null keeps no content.
    public DateTimeOffset? KeptUtc { get; set; }
    public string? KeptNotice { get; set; }

    // Set while the provider reports new mail by itself. It is asked now and then in any case.
    public DateTimeOffset? WatchedUntilUtc { get; set; }

    // Where the provider's record of changes was read to, as text that only its adapter understands. Null while nothing of the
    // mailbox is read.
    public string? Position { get; set; }
    public DateTimeOffset? CheckUtc { get; set; }
    public DateTimeOffset? CheckedUtc { get; set; }

    // What the last look at new messages came to, and the code of what stopped it.
    public int Checked { get; set; }
    public int Skipped { get; set; }
    public int Ignored { get; set; }
    public int Created { get; set; }
    public int Failed { get; set; }
    public string? Error { get; set; }

    // Set when the account is no longer connected. What was kept stays readable.
    public DateTimeOffset? DisconnectedUtc { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
