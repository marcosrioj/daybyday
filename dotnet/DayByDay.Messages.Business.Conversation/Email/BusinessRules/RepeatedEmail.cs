namespace DayByDay.Messages.Business.Conversation.Email.BusinessRules;

// When a new email is about something the planner may already hold. A reminder, a reply or an invitation is a new message
// about the same thing, so the message ID alone cannot tell. When in doubt the record is created: a repeated one can be
// deleted, but a missing one is never noticed. The comparison runs here and sends nothing to OpenAI.
internal static class RepeatedEmail
{
    public const int Page = 100;

    // For messages of one conversation, and for events that start together.
    public const double Related = 0.5;

    // For a reminder without a date of its own, where only the title and the sender agree.
    public const double Reminder = 0.8;
    public const int ReminderWords = 3;

    // Whether a record names the conversation. The link ends with the conversation ID, so a longer ID must not count.
    public static bool Links(string description, string? link)
    {
        if (link == null)
        {
            return false;
        }
        var at = description.IndexOf(link, StringComparison.Ordinal);
        var end = at + link.Length;
        return at >= 0 && (end == description.Length || !char.IsLetterOrDigit(description[end]));
    }
}
