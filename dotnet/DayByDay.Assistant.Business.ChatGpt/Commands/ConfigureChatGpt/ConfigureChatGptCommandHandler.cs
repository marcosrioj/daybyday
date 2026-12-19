using DayByDay.Assistant.Business.ChatGpt.OpenAi;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using MediatR;

namespace DayByDay.Assistant.Business.ChatGpt.Commands.ConfigureChatGpt;

// Accept only a model and fixed effort listed in the connected account's current catalogue.
internal sealed class ConfigureChatGptCommandHandler(ChatGptAccount account, ChatGptCatalog catalog)
    : IRequestHandler<ConfigureChatGptCommand, bool>
{
    public async Task<bool> Handle(ConfigureChatGptCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var profile = account.Profile();
        var models = await catalog.List(await account.AccessToken(ct), ct);
        var model = models.FirstOrDefault(item => item.Id == request.Model);
        if (
            model == null
            || (request.Effort == null ? model.Efforts.Length != 0 : !model.Efforts.Contains(request.Effort))
        )
        {
            throw new ApiErrorException("chatgpt_model_invalid");
        }
        ct.ThrowIfCancellationRequested();
        // Reread after the provider call so a concurrent sign-in or renewal keeps its tokens.
        var current = account.Profile();
        if (current.Subject != profile.Subject)
        {
            throw ApiErrorException.Conflict;
        }
        account.Save(current with { Model = model.Id, Effort = request.Effort });
        return true;
    }
}
