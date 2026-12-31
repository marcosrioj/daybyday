namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// What to look for in a mailbox. Each provider writes it as a query of its own. Text is plain words.
internal sealed record EmailFilter(
    string? Text = null,
    bool Unread = false,
    bool Inbox = false,
    DateTimeOffset? Since = null,
    DateTimeOffset? Before = null,
    bool Received = false
);
