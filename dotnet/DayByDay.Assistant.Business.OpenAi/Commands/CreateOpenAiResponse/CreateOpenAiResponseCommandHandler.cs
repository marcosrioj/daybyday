using DayByDay.Assistant.Business.OpenAi.Configuration;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.CreateOpenAiResponse;

// Send one request with the host's key and the model of its use.
internal sealed class CreateOpenAiResponseCommandHandler(OpenAiOptions options, OpenAiResponses responses)
    : IRequestHandler<CreateOpenAiResponseCommand, string>
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(45);

    public async Task<string> Handle(CreateOpenAiResponseCommand command, CancellationToken ct)
    {
        var use = command.Prompt.Use;
        if (options.ProblemFor(use) is { } problem)
        {
            throw new ApiErrorException(problem);
        }
        return await responses.Create(
            options.Key!,
            options.ModelFor(use)!,
            options.EffortFor(use),
            command.Prompt,
            Deadline,
            ct
        );
    }
}
