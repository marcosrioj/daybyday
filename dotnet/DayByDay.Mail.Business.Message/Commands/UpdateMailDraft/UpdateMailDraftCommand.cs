using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.UpdateMailDraft;

// MissingScope is the permission that a file of a question needs and the caller does not hold.
internal sealed record UpdateMailDraftCommand(
    string Id,
    MailDraftUpdateRequestDto Request,
    string? MissingScope = null
) : IRequest<bool>;
