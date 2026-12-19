using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.GetMailThread;

internal sealed record GetMailThreadQuery(string Id) : IRequest<MailThreadDto>;
