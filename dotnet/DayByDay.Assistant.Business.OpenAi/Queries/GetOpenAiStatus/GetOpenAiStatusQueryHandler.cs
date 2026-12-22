using DayByDay.Assistant.Business.OpenAi.Configuration;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Queries.GetOpenAiStatus;

// Problem names the first thing the host is missing. The key is never part of the answer.
internal sealed class GetOpenAiStatusQueryHandler(OpenAiOptions options)
    : IRequestHandler<GetOpenAiStatusQuery, OpenAiStatusDto>
{
    public Task<OpenAiStatusDto> Handle(GetOpenAiStatusQuery query, CancellationToken ct) =>
        Task.FromResult(
            new OpenAiStatusDto(options.Problem == null, options.Problem, options.Model, options.Effort)
        );
}
