using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.ConfigureOpenAi;

internal sealed record ConfigureOpenAiCommand(OpenAiSettingsRequestDto Request) : IRequest<bool>;
