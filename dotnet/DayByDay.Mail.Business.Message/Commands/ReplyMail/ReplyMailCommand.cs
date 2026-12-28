using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ReplyMail;

// MissingScope is the permission that a file of a question needs and the caller does not hold.
internal sealed record ReplyMailCommand(MailReplyRequestDto Request, string? MissingScope = null)
    : IRequest<string>;
