using DayByDay.Assistant.Business.ChatGpt.OpenAi;
using DayByDay.Models.Assistant.Dtos.ChatGpt;
using MediatR;

namespace DayByDay.Assistant.Business.ChatGpt.Queries.ListChatGptModels;

internal sealed class ListChatGptModelsQueryHandler(ChatGptAccount account, ChatGptCatalog catalog)
    : IRequestHandler<ListChatGptModelsQuery, ChatGptModelDto[]>
{
    public async Task<ChatGptModelDto[]> Handle(ListChatGptModelsQuery query, CancellationToken ct) =>
        await catalog.List(await account.AccessToken(ct), ct);
}
