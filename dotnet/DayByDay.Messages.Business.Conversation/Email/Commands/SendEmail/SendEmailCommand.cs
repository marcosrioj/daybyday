using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.SendEmail;

internal sealed record SendEmailCommand(EmailSendRequestDto Request, string? Approval, bool Preview)
    : IRequest<MessageSendResultDto>;
