using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.ReplyEmail;

internal sealed record ReplyEmailCommand(
    EmailLetters.Origin Origin,
    Guid? AccountId,
    MessageReplyRequestDto Request
) : IRequest<MessageSendResultDto>;
