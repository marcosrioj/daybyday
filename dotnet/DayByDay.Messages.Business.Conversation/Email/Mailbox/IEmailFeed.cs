namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// Says what changed in the mailbox, so that DayByDay sees new mail, sent copies, labels and deletions without reading it all.
internal interface IEmailFeed : IEmailProvider
{
    // Where the mailbox is now.
    Task<string> Latest(string token, CancellationToken ct);

    // What happened after a position. Null when the provider no longer knows the position. The same change can come twice.
    Task<EmailChanges?> Changes(string token, string position, CancellationToken ct);
}
