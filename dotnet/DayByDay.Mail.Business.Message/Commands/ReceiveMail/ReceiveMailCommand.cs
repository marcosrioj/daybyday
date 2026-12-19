using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ReceiveMail;

internal sealed record ReceiveMailCommand(MailPushRequestDto Request, string? Authorization) : IRequest<bool>;
