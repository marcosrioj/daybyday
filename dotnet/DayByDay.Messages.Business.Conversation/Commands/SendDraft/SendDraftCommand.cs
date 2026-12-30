using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.SendDraft;

internal sealed record SendDraftCommand(MessageRefDto Draft, MessageSendRequestDto Request)
    : IRequest<MessageSendResultDto>;
