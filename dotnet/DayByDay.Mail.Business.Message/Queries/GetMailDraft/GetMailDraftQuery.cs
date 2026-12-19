using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.GetMailDraft;

internal sealed record GetMailDraftQuery(string Id) : IRequest<MailDraftDto>;
