using DayByDay.Messages.Business.Conversation.Inbound;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.CompleteByReply;

// Completes the task of one reminder. True when the message was handled, also when nothing was done.
internal sealed record CompleteByReplyCommand(Arrival Arrival, ReplyTarget Target) : IRequest<bool>;
