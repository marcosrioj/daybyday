using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.SearchMail;

internal sealed record SearchMailQuery(MailSearchRequestDto Request) : IRequest<MailSearchPageDto>;
