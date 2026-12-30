namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// A mail service, such as Gmail. What it can do is said by the other interfaces of this folder that its class implements, so
// one that cannot do something has nothing to say about it. Supporting another service means registering another class.
//
// System labels have the same IDs at every provider: INBOX, UNREAD, STARRED, IMPORTANT, SENT, DRAFT, SPAM and TRASH. A
// search query is in the provider's own syntax. A position in the mailbox is text that only its provider understands.
// Every call takes an access token. A failure is one of the email_* codes, invalid_message or provider_reconnect.
internal interface IEmailProvider
{
    // The same ID as the account provider that connects the mailbox.
    string Id { get; }

    // How a task or an event names this mailbox as the place it came from. The account above also holds the calendar.
    string Source { get; }

    // The conversation in the provider's own web page, or null when it has none.
    string? WebLink(string email, string threadId);
}
