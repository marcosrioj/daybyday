using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Assistant.Business.OpenAi.Commands.CreateOpenAiResponse;
using DayByDay.Assistant.Business.OpenAi.Queries.GetOpenAiStatus;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Assistant.Business.OpenAi.Service;

public sealed class OpenAiService(ISender sender) : IOpenAiService
{
    public async Task<OpenAiStatusDto> Status(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OpenAi.Status");
        return await sender.Send(new GetOpenAiStatusQuery(), ct);
    }

    public async Task<string> Respond(OpenAiPrompt prompt, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        using var activity = FeatureTelemetry.Start("OpenAi.Respond");
        return await sender.Send(new CreateOpenAiResponseCommand(prompt), ct);
    }
}
