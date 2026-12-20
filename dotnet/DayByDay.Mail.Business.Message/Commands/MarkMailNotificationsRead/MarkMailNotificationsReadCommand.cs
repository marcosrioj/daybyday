using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.MarkMailNotificationsRead;

internal sealed record MarkMailNotificationsReadCommand(MailNotificationsReadRequestDto Request)
    : IRequest<bool>;
