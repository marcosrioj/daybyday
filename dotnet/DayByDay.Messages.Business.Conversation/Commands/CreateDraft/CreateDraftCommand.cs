using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.CreateDraft;

internal sealed record CreateDraftCommand(MessageDraftRequestDto Request) : IRequest<MessageDraftResultDto>;
