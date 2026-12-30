namespace DayByDay.Messages.Business.Conversation.Reminders;

// The channels that can remind the user, by their ID.
internal sealed class ReminderChannelSet(IEnumerable<IReminderChannel> channels)
{
    private readonly Dictionary<string, IReminderChannel> channels = channels.ToDictionary(
        channel => channel.Id,
        StringComparer.Ordinal
    );

    public IReminderChannel? Find(string? channel) =>
        channel == null ? null : channels.GetValueOrDefault(channel);

    public IReminderChannel Of(string channel) => channels[channel];
}
