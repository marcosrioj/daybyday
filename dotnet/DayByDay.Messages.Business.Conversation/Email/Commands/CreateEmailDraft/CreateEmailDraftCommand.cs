using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CreateEmailDraft;

internal sealed record CreateEmailDraftCommand(EmailDraftRequestDto Request)
    : IRequest<MessageDraftResultDto>;
