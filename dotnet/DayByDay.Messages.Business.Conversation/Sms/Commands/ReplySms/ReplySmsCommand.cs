using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ReplySms;

internal sealed record ReplySmsCommand(Guid ThreadId, MessageReplyRequestDto Request)
    : IRequest<MessageSendResultDto>;
