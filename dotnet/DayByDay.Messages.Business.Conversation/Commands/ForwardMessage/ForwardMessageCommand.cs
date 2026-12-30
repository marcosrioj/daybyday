using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.ForwardMessage;

internal sealed record ForwardMessageCommand(MessageRefDto Message, MessageForwardRequestDto Request)
    : IRequest<MessageSendResultDto>;
