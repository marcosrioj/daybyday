using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.GetDelivery;

public sealed record GetDeliveryQuery(Guid MessageId) : IRequest<MessageDeliveryDto>;
