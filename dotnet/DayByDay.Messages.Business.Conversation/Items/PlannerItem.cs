using DayByDay.Messages.Common.Persistence.Entities;

namespace DayByDay.Messages.Business.Conversation.Items;

// What text messages need to know about one task, event or occurrence, read from its record. Series says that the ID names
// a whole repeating event instead of one of its dates. ReminderUtc are the instants that a task already has.
public sealed record PlannerItem(
    string Kind,
    string Id,
    string Title,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    DateOnly? Date,
    DateTimeOffset[] ReminderUtc,
    string Version,
    bool Repeats,
    bool Series,
    bool ReadOnly,
    bool Completed,
    bool OpenSteps,
    string? ListId
)
{
    // Where an event takes place. A task has none.
    public string Location { get; init; } = "";

    public bool IsTask => Kind == ConversationEntry.Task;

    // Completing it means one thing: no later date, no open step, and a record that DayByDay may change.
    public bool Simple => IsTask && !Repeats && !OpenSteps && !ReadOnly;

    // The name of the record in the activity log.
    public string Target => IsTask ? $"list={ListId} task={Id}" : $"primary event={Id}";

    // What a message was about. DONE and CONFIRM do nothing after one of these changed. The version alone would not do,
    // because a sync raises it without changing anything that a person can see.
    public string About =>
        string.Join(
            '\n',
            Kind,
            Id,
            Title,
            StartUtc?.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            EndUtc?.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            Date?.ToString("O", System.Globalization.CultureInfo.InvariantCulture)
        );
}
