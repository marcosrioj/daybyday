using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Assistant.Business.OpenAi.Platform;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Constants;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Commands.SavePlatformKey;

// Save a key only after OpenAI accepts it for the model list. The previous model choice is kept.
internal sealed class SavePlatformKeyCommandHandler(
    PlatformAccount platform,
    PlatformCatalog catalog,
    TimeProvider clock
) : IRequestHandler<SavePlatformKeyCommand, bool>
{
    public async Task<bool> Handle(SavePlatformKeyCommand command, CancellationToken ct)
    {
        var key = command.Request.Key?.Trim();
        if (!PlatformAccount.Valid(key))
        {
            throw new ApiErrorException("openai_key_invalid");
        }
        await catalog.List(new OpenAiConnection(OpenAiProviders.Platform, key!), ct);
        ct.ThrowIfCancellationRequested();
        var current = platform.Current();
        platform.Save(
            new PlatformProfile
            {
                Key = key,
                SavedUtc = clock.GetUtcNow(),
                Model = current?.Model,
                Effort = current?.Effort,
            }
        );
        return true;
    }
}
