using DayByDay.Assistant.Business.ChatGpt.OpenAi;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using MediatR;

namespace DayByDay.Assistant.Business.ChatGpt.Commands.CreateChatGptResponse;

internal sealed class CreateChatGptResponseCommandHandler(ChatGptAccount account, ChatGptResponses responses)
    : IRequestHandler<CreateChatGptResponseCommand, string>
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(45);

    public async Task<string> Handle(CreateChatGptResponseCommand command, CancellationToken ct)
    {
        var prompt = command.Prompt;
        var profile = account.Profile();
        if (profile.Model == null)
        {
            throw new ApiErrorException("chatgpt_model_required");
        }
        var token = await account.AccessToken(ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Deadline);
        return await responses.Create(
            token,
            profile.Model,
            profile.Effort,
            prompt.Instructions,
            prompt.Input,
            prompt.SchemaName,
            prompt.Schema,
            timeout.Token
        );
    }
}
