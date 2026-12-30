using DayByDay.Models.Messages.Dtos.Settings;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.RestoreMessageChoices;

public sealed record RestoreMessageChoicesCommand(MessageChoiceDto[] Choices) : IRequest<bool>;
