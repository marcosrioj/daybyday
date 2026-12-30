using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.GetRecordMessages;

public sealed record GetRecordMessagesQuery(string ItemKind, string ItemId) : IRequest<MessageRecordDto>;
