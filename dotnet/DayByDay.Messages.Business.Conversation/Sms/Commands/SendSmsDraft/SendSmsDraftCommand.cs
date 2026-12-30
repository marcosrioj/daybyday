using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.SendSmsDraft;

internal sealed record SendSmsDraftCommand(Guid Id, string? Approval) : IRequest<MessageSendResultDto>;
