using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.SavePlatformKey;

internal sealed record SavePlatformKeyCommand(OpenAiKeyRequestDto Request) : IRequest<bool>;
