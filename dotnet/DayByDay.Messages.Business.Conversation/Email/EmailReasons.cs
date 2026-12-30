namespace DayByDay.Messages.Business.Conversation.Email;

// Why an email is not read any further. Each one is an outcome of its receipt, and of its first step when it is kept.
internal static class EmailReasons
{
    public const string Missing = "missing";
    public const string Known = "known";

    // A copy of what DayByDay sent, or what the user wrote elsewhere.
    public const string SentCopy = "sent_copy";
    public const string Written = "written_elsewhere";

    // From the user's own address without being sent from the mailbox, so nothing says who wrote it.
    public const string OwnAddress = "own_address";
    public const string Draft = "draft";
    public const string Spam = "spam";
    public const string Trash = "trash";
    public const string Category = "category";
    public const string NotInbox = "not_in_inbox";
    public const string Blocked = "blocked";

    // A server could not deliver it yet and goes on trying.
    public const string Delayed = "delayed";

    // It was in the mailbox before DayByDay looked at it, so it was copied and nothing else happened.
    public const string Earlier = "earlier";
}
