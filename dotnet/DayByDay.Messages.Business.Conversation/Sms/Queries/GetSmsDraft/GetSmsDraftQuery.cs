using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Queries.GetSmsDraft;

internal sealed record GetSmsDraftQuery(Guid Id) : IRequest<MessageDraftDto>;
