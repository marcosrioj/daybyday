using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.UpdateMailDraft;

internal sealed record UpdateMailDraftCommand(string Id, MailDraftUpdateRequestDto Request) : IRequest<bool>;
