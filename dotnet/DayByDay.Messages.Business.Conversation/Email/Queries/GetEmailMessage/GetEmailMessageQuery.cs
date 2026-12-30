using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailMessage;

internal sealed record GetEmailMessageQuery(string RemoteId, Guid? AccountId) : IRequest<EmailMessageDto>;
