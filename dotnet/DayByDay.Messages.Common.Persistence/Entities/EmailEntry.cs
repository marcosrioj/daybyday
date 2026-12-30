namespace DayByDay.Messages.Common.Persistence.Entities;

// What only an email has. Subject, addresses and header IDs are encrypted, and the digests find them. The IDs of the mailbox
// are its own and say nothing. The text is the body of the message.
public sealed class EmailEntry
{
    // Who or what wrote it, as its headers say. Only a person gets as far as OpenAI.
    public const string Person = "person";
    public const string Automatic = "automatic";
    public const string List = "list";
    public const string Calendar = "calendar";
    public const string Away = "away";
    public const string Bounce = "bounce";

    // The same ID as the message.
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid MailboxId { get; init; }

    // The message, its thread and its draft in the mailbox. Null until the provider took it.
    public string? ExternalId { get; set; }
    public string? ThreadId { get; set; }
    public string? DraftId { get; set; }

    // Message-ID of the email and the ones it answers, oldest first. HeaderDigest finds the email that an answer names.
    public required string HeaderId { get; set; }
    public string? HeaderDigest { get; set; }
    public required string References { get; set; }
    public required string Subject { get; set; }
    public required string Sender { get; set; }
    public string? SenderDigest { get; set; }
    public required string ReplyTo { get; set; }
    public required string To { get; set; }
    public required string Cc { get; set; }
    public required string Bcc { get; set; }
    public required string Nature { get; set; }

    // The provider checked that the sender's domain sent it.
    public bool Verified { get; set; }

    // False when only that it arrived and what came of it is known here, and none of its content.
    public bool Kept { get; set; }

    // The text was longer than what is kept. The mailbox has all of it.
    public bool Shortened { get; set; }

    // How it was in the mailbox when that was last seen. Reading it here changes none of these.
    public bool Seen { get; set; }
    public bool Starred { get; set; }
    public bool Inbox { get; set; }
    public bool Spam { get; set; }
    public bool Trashed { get; set; }
    public DateTimeOffset? FlaggedUtc { get; set; }

    // The mailbox no longer has it.
    public DateTimeOffset? MissingUtc { get; set; }

    // The files of an email that the mailbox does not have yet: their object in the store, the digest of its content, and the
    // key that opens it, encrypted with the key of the user.
    public string? ContentKey { get; set; }
    public string? ContentDigest { get; set; }
    public string? ContentSecret { get; set; }
    public DateTimeOffset SavedUtc { get; init; }
}
