using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.GetMessage;

internal sealed record GetMessageQuery(Guid Id) : IRequest<MessageDto>;
