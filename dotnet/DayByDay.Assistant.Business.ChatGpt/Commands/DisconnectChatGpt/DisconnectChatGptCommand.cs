using MediatR;

namespace DayByDay.Assistant.Business.ChatGpt.Commands.DisconnectChatGpt;

internal sealed record DisconnectChatGptCommand : IRequest<bool>;
