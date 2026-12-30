using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Sms;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.CreateSmsDraft;

internal sealed record CreateSmsDraftCommand(SmsDraftRequestDto Request) : IRequest<MessageDraftResultDto>;
