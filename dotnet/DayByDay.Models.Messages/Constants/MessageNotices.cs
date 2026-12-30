namespace DayByDay.Models.Messages.Constants;

// The words that a user sees before DayByDay keeps the content of a mailbox, and before OpenAI reads the messages of an
// account. The date of an agreement is kept with its version, so a change to the words needs a new one here.
public static class MessageNotices
{
    public const string Keeping = "2026-12-30";
    public const string Reading = "2026-12-30";

    // What a user had agreed to before messages of all channels came together: OpenAI reading their texts, or sorting their
    // new mail. It covers what it covered then, and nothing that came later.
    public const string Former = "former";
}
