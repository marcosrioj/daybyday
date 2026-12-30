using DayByDay.Messages.Business.Conversation.BusinessRules;

namespace DayByDay.Messages.Business.Conversation.Inbound;

// What sorting needs to know about one message. Words is what OpenAI reads of it. Writer is null for the user's own message
// and empty for somebody without a name, and Sender is their digest, which a limit counts. Provider and ExternalId name the
// message as the source of a record in the planner, so that one message makes one record. Link leads to the message at its
// provider, and MeetingLink to the meeting that it is about.
internal sealed record SortJob(
    string Words,
    string? Writer,
    string? Sender,
    PreferenceRules.Effective Allows,
    TimeZoneInfo Zone,
    string TaskListId,
    string Provider,
    string ExternalId,
    string? Link,
    string? MeetingLink
)
{
    // Set for an email only. Thread is the one of the mailbox, which finds a task that an earlier message made.
    public SortMail? Mail { get; init; }
    public string? Thread { get; init; }
}
