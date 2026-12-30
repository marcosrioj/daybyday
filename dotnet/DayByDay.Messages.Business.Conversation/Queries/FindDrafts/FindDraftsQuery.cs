using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.FindDrafts;

internal sealed record FindDraftsQuery(MessageDraftQueryDto Filter) : IRequest<MessageDraftFindDto>;
