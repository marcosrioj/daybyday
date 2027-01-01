using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.CompleteByReply;

// Completes the task of one reminder. True when the message was handled, also when nothing was done.
internal sealed record CompleteByReplyCommand(
    Arrival Arrival,
    ReplyTarget Target,
    OpenAiModelDto? ReplyModel = null
) : IRequest<bool>;
