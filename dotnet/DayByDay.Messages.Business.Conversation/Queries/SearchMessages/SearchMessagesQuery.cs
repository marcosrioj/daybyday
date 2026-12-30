using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.SearchMessages;

internal sealed record SearchMessagesQuery(MessageSearchRequestDto Request)
    : IRequest<MessageSearchResultDto>;
