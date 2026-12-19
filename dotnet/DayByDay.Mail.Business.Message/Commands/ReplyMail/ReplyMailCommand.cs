using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ReplyMail;

internal sealed record ReplyMailCommand(MailReplyRequestDto Request) : IRequest<string>;
