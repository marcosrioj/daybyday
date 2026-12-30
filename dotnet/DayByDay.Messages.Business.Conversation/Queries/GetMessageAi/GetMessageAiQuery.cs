using DayByDay.Models.Messages.Dtos.Settings;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.GetMessageAi;

internal sealed record GetMessageAiQuery : IRequest<MessageAiDto>;
