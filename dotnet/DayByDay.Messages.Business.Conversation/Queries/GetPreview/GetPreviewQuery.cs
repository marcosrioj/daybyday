using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.GetPreview;

internal sealed record GetPreviewQuery(MessagePreviewRequestDto Request) : IRequest<MessagePreviewResultDto>;
