using MediatR;

namespace DayByDay.Assistant.Business.ChatGpt.Commands.AuthorizeChatGpt;

internal sealed record AuthorizeChatGptCommand : IRequest<string>;
