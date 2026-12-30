using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Sms;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.UpdateSmsDraft;

internal sealed record UpdateSmsDraftCommand(Guid Id, SmsDraftUpdateRequestDto Request)
    : IRequest<MessageDraftResultDto>;
