using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailDraft;

internal sealed record GetEmailDraftQuery(Guid Id) : IRequest<MessageDraftDto>;
