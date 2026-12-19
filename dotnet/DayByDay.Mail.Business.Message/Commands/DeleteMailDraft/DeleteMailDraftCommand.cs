using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.DeleteMailDraft;

internal sealed record DeleteMailDraftCommand(MailDraftActionRequestDto Request) : IRequest<bool>;
