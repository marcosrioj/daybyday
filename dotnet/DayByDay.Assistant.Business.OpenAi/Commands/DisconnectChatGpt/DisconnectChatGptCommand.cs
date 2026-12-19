using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.DisconnectChatGpt;

internal sealed record DisconnectChatGptCommand : IRequest<bool>;
