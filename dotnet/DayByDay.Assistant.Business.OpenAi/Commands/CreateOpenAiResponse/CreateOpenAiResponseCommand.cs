using DayByDay.Assistant.Business.OpenAi.Abstractions;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.CreateOpenAiResponse;

internal sealed record CreateOpenAiResponseCommand(OpenAiPrompt Prompt) : IRequest<string>;
