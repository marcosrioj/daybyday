using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Queries.ListOpenAiModels;

internal sealed class ListOpenAiModelsQueryHandler(OpenAiConnections connections)
    : IRequestHandler<ListOpenAiModelsQuery, OpenAiModelDto[]>
{
    public async Task<OpenAiModelDto[]> Handle(ListOpenAiModelsQuery query, CancellationToken ct) =>
        await connections.Models(await connections.Open(query.Provider, ct), ct);
}
