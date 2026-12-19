using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.AuthorizeChatGpt;

internal sealed record AuthorizeChatGptCommand : IRequest<string>;
