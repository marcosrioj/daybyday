namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// What a text message is about, as far as that is certain without understanding its words. Every list is newest first.
internal static class MatterRules
{
    // Two reminders within this time reach a person as one. A short answer can then mean either of them.
    private static readonly TimeSpan Together = TimeSpan.FromHours(1);

    // One conversation that the writer got a message about: a reminder of the user's own, or one with another person.
    // SentUtc is when the last message about it went to the writer. Closed says that the conversation is over, which the
    // writer may not know. Open says that something is left to do: the task or event of a reminder, a message that the user
    // did not answer, or an appointment that the person did not confirm.
    // Simple says that it is a task which a text can complete, and Timed that it has a time of day. Said holds the last
    // messages of the two people, oldest first. Linked are the other tasks and events that the user linked to the
    // conversation. They decide nothing here: a text answers, confirms and completes only what the messages were about. Free
    // says that the conversation is about no task or event, so it has neither a title nor a time. Subject is the one of an
    // email.
    public sealed record Matter(
        Guid ThreadId,
        bool Reminder,
        DateTimeOffset SentUtc,
        bool Closed,
        bool Open,
        bool IsTask,
        bool Simple,
        string Title,
        string When,
        bool Timed,
        string Person,
        IReadOnlyList<Line> Said
    )
    {
        public IReadOnlyList<Link> Linked { get; init; } = [];
        public bool Free { get; init; }
        public string Subject { get; init; } = "";
    }

    public sealed record Line(bool ByUser, string Text);

    public sealed record Link(bool IsTask, string Title);

    // DONE and SNOOZE answer the last reminder. When others came shortly before it, the word means the only one where
    // something is left to do, and only the reminder of a simple task offers DONE. Null when it could mean several.
    public static Matter? LastReminder(IReadOnlyList<Matter> matters, bool done)
    {
        var reminders = matters.Where(matter => matter.Reminder).ToArray();
        var open = reminders
            .Where(matter => matter.Open && reminders[0].SentUtc - matter.SentUtc < Together)
            .ToArray();
        if (done && open.Any(matter => matter.Simple))
        {
            open = [.. open.Where(matter => matter.Simple)];
        }
        return open.Length switch
        {
            0 => reminders.FirstOrDefault(),
            1 => open[0],
            _ => null,
        };
    }

    // The user's own words are for a person when only one person waits for an answer and nothing came after their message.
    public static Matter? OnlyQuestion(IReadOnlyList<Matter> matters) =>
        matters.Count(IsQuestion) == 1 && IsQuestion(matters[0]) ? matters[0] : null;

    // CONFIRM is certain when the last message was about the only appointment that nobody confirmed.
    public static bool Confirms(IReadOnlyList<Matter> matters) =>
        matters.Count(matter => matter.Open) == 1 && matters[0].Open;

    private static bool IsQuestion(Matter matter) => matter is { Reminder: false, Open: true };
}
