using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.ListBlocked;

public sealed record ListBlockedQuery : IRequest<MessagePersonDto[]>;
