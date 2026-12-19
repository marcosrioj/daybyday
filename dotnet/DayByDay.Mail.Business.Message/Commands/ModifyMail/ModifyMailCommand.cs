using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ModifyMail;

internal sealed record ModifyMailCommand(MailModifyRequestDto Request) : IRequest<bool>;
