using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.ReadMessage;

internal sealed record ReadMessageQuery(MessageRefDto Message) : IRequest<MessageReadDto>;
