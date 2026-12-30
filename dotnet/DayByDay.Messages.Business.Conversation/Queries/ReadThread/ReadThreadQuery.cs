using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.ReadThread;

internal sealed record ReadThreadQuery(MessageRefDto Thread, int Offset = 0) : IRequest<MessageThreadReadDto>;
