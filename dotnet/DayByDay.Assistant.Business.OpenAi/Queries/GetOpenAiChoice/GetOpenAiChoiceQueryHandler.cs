using DayByDay.Assistant.Business.OpenAi.ChatGpt;
using DayByDay.Assistant.Business.OpenAi.Platform;
using DayByDay.Assistant.Business.OpenAi.Storage;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Constants;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Queries.GetOpenAiChoice;

// Status can show defaults when storage fails. A backup needs the saved values or a read error.
internal sealed class GetOpenAiChoiceQueryHandler(IOpenAiStore store)
    : IRequestHandler<GetOpenAiChoiceQuery, OpenAiChoiceDto>
{
    public Task<OpenAiChoiceDto> Handle(GetOpenAiChoiceQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var choice = store.Read<OpenAiChoice>(OpenAiChoice.FileName);
        if (choice != null && !OpenAiProviders.IsValid(choice.Provider))
        {
            throw new ApiErrorException("openai_storage_unavailable", 503);
        }
        var plan = store.Read<ChatGptProfile>(ChatGptProfile.FileName);
        var platform = store.Read<PlatformProfile>(PlatformProfile.FileName);
        return Task.FromResult(
            new OpenAiChoiceDto(
                choice?.Provider ?? OpenAiProviders.ChatGpt,
                plan?.Model,
                plan?.Effort,
                platform?.Model,
                platform?.Effort
            )
        );
    }
}
