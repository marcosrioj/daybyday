using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.RestoreOpenAiChoice;

internal sealed record RestoreOpenAiChoiceCommand(OpenAiChoiceDto Choice) : IRequest<bool>;
