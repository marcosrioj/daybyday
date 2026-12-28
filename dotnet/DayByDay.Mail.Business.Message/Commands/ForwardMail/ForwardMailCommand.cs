using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ForwardMail;

// MissingScope is the permission that a file of a question needs and the caller does not hold.
internal sealed record ForwardMailCommand(MailForwardRequestDto Request, string? MissingScope = null)
    : IRequest<string>;
