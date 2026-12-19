using DayByDay.Models.Assistant.Dtos.ChatGpt;
using MediatR;

namespace DayByDay.Assistant.Business.ChatGpt.Commands.ConfigureChatGpt;

internal sealed record ConfigureChatGptCommand(ChatGptSettingsRequestDto Request) : IRequest<bool>;
