using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ConfigureMail;

internal sealed record ConfigureMailCommand(MailSettingsRequestDto Request) : IRequest<bool>;
