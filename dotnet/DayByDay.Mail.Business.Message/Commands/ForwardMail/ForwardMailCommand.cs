using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ForwardMail;

internal sealed record ForwardMailCommand(MailForwardRequestDto Request) : IRequest<string>;
