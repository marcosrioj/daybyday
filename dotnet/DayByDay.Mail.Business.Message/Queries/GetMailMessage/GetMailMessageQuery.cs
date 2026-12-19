using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.GetMailMessage;

internal sealed record GetMailMessageQuery(string Id) : IRequest<MailMessageDto>;
