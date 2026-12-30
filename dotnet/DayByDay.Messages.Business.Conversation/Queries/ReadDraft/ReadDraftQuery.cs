using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.ReadDraft;

internal sealed record ReadDraftQuery(MessageRefDto Draft) : IRequest<MessageDraftReadDto>;
