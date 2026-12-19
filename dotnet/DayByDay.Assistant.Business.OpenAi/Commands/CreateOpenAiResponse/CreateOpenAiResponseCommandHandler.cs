using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.CreateOpenAiResponse;

// Send one request through the selected connection with the model saved for it.
internal sealed class CreateOpenAiResponseCommandHandler(
    OpenAiConnections connections,
    OpenAiResponses responses
) : IRequestHandler<CreateOpenAiResponseCommand, string>
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(45);

    public async Task<string> Handle(CreateOpenAiResponseCommand command, CancellationToken ct)
    {
        var provider = connections.Provider();
        var (model, effort) = connections.Saved(provider);
        if (model == null)
        {
            throw new ApiErrorException("openai_model_required");
        }
        var connection = await connections.Open(provider, ct);
        return await responses.Create(connection, model, effort, command.Prompt, Deadline, ct);
    }
}
