using DayByDay.Assistant.Business.ChatGpt.Abstractions;
using MediatR;

namespace DayByDay.Assistant.Business.ChatGpt.Commands.CreateChatGptResponse;

internal sealed record CreateChatGptResponseCommand(ChatGptPrompt Prompt) : IRequest<string>;
