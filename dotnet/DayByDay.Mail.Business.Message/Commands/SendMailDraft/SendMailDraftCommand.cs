using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.SendMailDraft;

internal sealed record SendMailDraftCommand(MailDraftActionRequestDto Request) : IRequest<string>;
