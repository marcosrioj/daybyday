using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.ListDrafts;

internal sealed record ListDraftsQuery(MessageDraftQueryDto Filter) : IRequest<MessageDraftPageDto>;
