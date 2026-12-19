using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.CreateMailDraft;

internal sealed record CreateMailDraftCommand(MailDraftCreateRequestDto Request) : IRequest<string>;
