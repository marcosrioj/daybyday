using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.ListMailDrafts;

internal sealed record ListMailDraftsQuery(MailDraftSearchRequestDto Request) : IRequest<MailDraftPageDto>;
