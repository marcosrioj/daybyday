using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.GetMessageStatus;

internal sealed record GetMessageStatusQuery : IRequest<MessageStatusDto>;
