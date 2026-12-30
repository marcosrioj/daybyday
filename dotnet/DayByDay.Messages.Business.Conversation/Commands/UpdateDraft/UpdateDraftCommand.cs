using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.UpdateDraft;

internal sealed record UpdateDraftCommand(MessageRefDto Draft, MessageDraftUpdateRequestDto Request)
    : IRequest<MessageDraftResultDto>;
