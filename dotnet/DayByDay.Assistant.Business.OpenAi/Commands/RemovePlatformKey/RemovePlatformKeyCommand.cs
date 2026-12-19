using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.RemovePlatformKey;

internal sealed record RemovePlatformKeyCommand : IRequest<bool>;
