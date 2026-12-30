using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.GetMessageActivity;

internal sealed record GetMessageActivityQuery : IRequest<MessageActivityDto>;
