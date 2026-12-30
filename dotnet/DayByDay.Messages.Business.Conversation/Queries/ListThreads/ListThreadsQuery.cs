using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.ListThreads;

public sealed record ListThreadsQuery(MessageThreadQueryDto Filter) : IRequest<MessageThreadPageDto>;
