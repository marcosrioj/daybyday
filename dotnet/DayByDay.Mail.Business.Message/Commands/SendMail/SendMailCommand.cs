using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.SendMail;

internal sealed record SendMailCommand(MailSendRequestDto Request) : IRequest<string>;
