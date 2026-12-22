using DayByDay.Assistant.Business.OpenAi.ChatGpt;
using DayByDay.Assistant.Business.OpenAi.Platform;
using DayByDay.Assistant.Business.OpenAi.Storage;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Constants;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Assistant.Business.OpenAi.Inference;

// Resolves the selected connection, its credential and the model saved for it. Both connections send
// the same Responses request; only the credential, the catalogue and the failure codes differ.
internal sealed class OpenAiConnections(
    IOpenAiStore store,
    ICurrentUser user,
    ChatGptAccount chatgpt,
    PlatformAccount platform,
    ChatGptCatalog plan,
    PlatformCatalog api
)
{
    public static string Checked(string? provider) =>
        OpenAiProviders.IsValid(provider)
            ? provider!
            : throw new ApiErrorException("openai_provider_invalid");

    // Signing in with ChatGPT uses the installation's loopback callback and the owner's plan. A member brings an API key.
    public bool Owner => UserRoles.IsOwner(user.UserId);

    public string Provider() =>
        store.Read<OpenAiChoice>(OpenAiChoice.FileName)?.Provider is { } provider
        && OpenAiProviders.IsValid(provider)
        && (Owner || provider == OpenAiProviders.Platform)
            ? provider
        : Owner ? OpenAiProviders.ChatGpt
        : OpenAiProviders.Platform;

    public void Select(string provider) =>
        store.Write(OpenAiChoice.FileName, new OpenAiChoice { Provider = Allowed(provider) });

    public void RequireOwner()
    {
        if (!Owner)
        {
            throw new ApiErrorException("owner_only", 403);
        }
    }

    private string Allowed(string provider)
    {
        var checkedProvider = Checked(provider);
        if (checkedProvider == OpenAiProviders.ChatGpt)
        {
            RequireOwner();
        }
        return checkedProvider;
    }

    public async Task<OpenAiConnection> Open(string provider, CancellationToken ct) =>
        Allowed(provider) == OpenAiProviders.Platform
            ? new OpenAiConnection(provider, platform.Profile().Key!)
            : new OpenAiConnection(provider, await chatgpt.AccessToken(ct));

    public async Task<OpenAiModelDto[]> Models(OpenAiConnection connection, CancellationToken ct) =>
        connection.Provider == OpenAiProviders.Platform
            ? await api.List(connection, ct)
            : await plan.List(connection, ct);

    // The model saved for the provider, or null when none was chosen yet.
    public (string? Model, string? Effort) Saved(string provider)
    {
        if (Allowed(provider) == OpenAiProviders.Platform)
        {
            var key = platform.Profile();
            return (key.Model, key.Effort);
        }
        var account = chatgpt.Profile();
        return (account.Model, account.Effort);
    }
}
