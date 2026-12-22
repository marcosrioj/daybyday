using DayByDay.Assistant.Business.OpenAi.ChatGpt;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Assistant.Business.OpenAi.Platform;
using DayByDay.Assistant.Business.OpenAi.Storage;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Constants;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.RestoreOpenAiChoice;

// Write a saved choice back without calling OpenAI. Sign-in tokens and the API key stay as they are, so a
// restored model applies once its connection works. Settings → OpenAI shows a model OpenAI no longer offers.
internal sealed class RestoreOpenAiChoiceCommandHandler(
    OpenAiConnections connections,
    IOpenAiStore store,
    ChatGptAccount chatgpt,
    PlatformAccount platform
) : IRequestHandler<RestoreOpenAiChoiceCommand, bool>
{
    public Task<bool> Handle(RestoreOpenAiChoiceCommand command, CancellationToken ct)
    {
        var choice = command.Choice;
        var provider = OpenAiConnections.Checked(choice.Provider);
        if (
            !Valid(choice.ChatGptModel, choice.ChatGptEffort)
            || !Valid(choice.PlatformModel, choice.PlatformEffort)
        )
        {
            throw new ApiErrorException("openai_model_invalid");
        }
        ct.ThrowIfCancellationRequested();

        // A profile without a sign-in keeps the model through the next sign-in, as Begin would create it.
        // Only the owner has a ChatGPT sign-in. A member's archive restores their API key choice alone.
        var plan = connections.Owner ? store.Read<ChatGptProfile>(ChatGptProfile.FileName) : null;
        if (connections.Owner && plan == null && choice.ChatGptModel != null)
        {
            plan = new ChatGptProfile { HostId = Guid.NewGuid() };
        }
        if (plan != null && (plan.Model != choice.ChatGptModel || plan.Effort != choice.ChatGptEffort))
        {
            chatgpt.Save(plan with { Model = choice.ChatGptModel, Effort = choice.ChatGptEffort });
        }

        var key = platform.Current();
        if (key == null && choice.PlatformModel != null)
        {
            key = new PlatformProfile();
        }
        if (key != null && (key.Model != choice.PlatformModel || key.Effort != choice.PlatformEffort))
        {
            platform.Save(key with { Model = choice.PlatformModel, Effort = choice.PlatformEffort });
        }

        if (connections.Provider() != provider && (connections.Owner || provider == OpenAiProviders.Platform))
        {
            connections.Select(provider);
        }
        return Task.FromResult(true);
    }

    // A reasoning level needs a model. Both come from OpenAI's lists, so only their shape is checked here.
    private static bool Valid(string? model, string? effort) =>
        (model == null ? effort == null : Text(model, 128)) && (effort == null || Text(effort, 32));

    private static bool Text(string value, int limit) =>
        value.Length <= limit
        && value.Length > 0
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ':' or '/');
}
