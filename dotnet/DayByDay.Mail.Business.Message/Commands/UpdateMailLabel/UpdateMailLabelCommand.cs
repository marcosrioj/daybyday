using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.UpdateMailLabel;

internal sealed record UpdateMailLabelCommand(string Id, MailLabelUpdateRequestDto Request) : IRequest<bool>;
