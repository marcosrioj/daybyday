using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.CreateMailLabel;

internal sealed record CreateMailLabelCommand(MailLabelCreateRequestDto Request) : IRequest<string>;
