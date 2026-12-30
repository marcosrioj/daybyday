namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// Tells DayByDay about new mail by itself. Without it the mailbox is only asked now and then.
internal interface IEmailWatch : IEmailProvider
{
    // Whether an admin set the installation up for it.
    bool CanWatch { get; }

    // Asks the provider to report new inbox mail until ExpiresUtc. Position is where the mailbox is now.
    Task<EmailWatch> StartWatch(string token, CancellationToken ct);
    Task StopWatch(string token, CancellationToken ct);

    // Whether the position already covers what a notification reported.
    bool Covers(string position, string reported);
}
