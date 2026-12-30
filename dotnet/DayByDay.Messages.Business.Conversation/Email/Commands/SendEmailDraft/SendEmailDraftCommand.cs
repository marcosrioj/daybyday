using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.SendEmailDraft;

internal sealed record SendEmailDraftCommand(Guid Id, string? Approval) : IRequest<MessageSendResultDto>;
