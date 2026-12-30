using DayByDay.Messages.Common.Persistence.Entities;

namespace DayByDay.Messages.Business.Conversation.Inbound;

// The channels of the installation by their ID. Each message names its own.
internal sealed class MessageChannelSet(IEnumerable<IMessageChannel> channels)
{
    private readonly Dictionary<string, IMessageChannel> channels = channels.ToDictionary(
        channel => channel.Id,
        StringComparer.Ordinal
    );

    public IMessageChannel Of(string channel) => channels[channel];

    public IMessageChannel Of(Letter letter) => channels[letter.Message.Channel];

    public IMessageChannel Of(MessageEntry message) => channels[message.Channel];
}
