using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.GetThread;

// Offset passes over so many of the newest messages, to read the earlier ones.
public sealed record GetThreadQuery(Guid Id, int Offset = 0) : IRequest<MessageThreadDto>;
