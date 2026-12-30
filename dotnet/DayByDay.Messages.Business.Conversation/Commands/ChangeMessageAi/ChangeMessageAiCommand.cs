using DayByDay.Models.Messages.Dtos.Settings;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.ChangeMessageAi;

internal sealed record ChangeMessageAiCommand(MessageAiRequestDto Request) : IRequest<bool>;
