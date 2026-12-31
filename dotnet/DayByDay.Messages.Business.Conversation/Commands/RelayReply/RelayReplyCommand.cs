using DayByDay.Messages.Business.Conversation.Inbound;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.RelayReply;

// Passes the owner's own words on to the person of one conversation. True when the message was handled, also when nothing
// was sent.
internal sealed record RelayReplyCommand(Arrival Arrival, ReplyTarget Target, string Words) : IRequest<bool>;
