using DayByDay.Messages.Business.Conversation.Inbound;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.SnoozeByReply;

// Moves one reminder by some minutes. True when the message was handled, also when nothing was done.
internal sealed record SnoozeByReplyCommand(Arrival Arrival, ReplyTarget Target, int Minutes)
    : IRequest<bool>;
