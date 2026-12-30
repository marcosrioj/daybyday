using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailThread;

internal sealed record GetEmailThreadQuery(string RemoteThreadId, Guid? AccountId) : IRequest<EmailThreadDto>;
