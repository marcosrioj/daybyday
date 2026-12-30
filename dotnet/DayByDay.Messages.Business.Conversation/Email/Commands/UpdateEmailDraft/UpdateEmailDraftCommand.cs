using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.UpdateEmailDraft;

internal sealed record UpdateEmailDraftCommand(Guid Id, EmailDraftUpdateRequestDto Request)
    : IRequest<MessageDraftResultDto>;
