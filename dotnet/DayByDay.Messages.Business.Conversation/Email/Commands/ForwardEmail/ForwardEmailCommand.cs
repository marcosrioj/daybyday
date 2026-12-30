using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.ForwardEmail;

internal sealed record ForwardEmailCommand(
    EmailLetters.Origin Origin,
    Guid? AccountId,
    MessageForwardRequestDto Request
) : IRequest<MessageSendResultDto>;
