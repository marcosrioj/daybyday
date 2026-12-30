using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.GetDraft;

internal sealed record GetDraftQuery(Guid Id) : IRequest<MessageDraftDto>;
