using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Assistant.Business.OpenAi.Commands.AuthorizeChatGpt;
using DayByDay.Assistant.Business.OpenAi.Commands.ConfigureOpenAi;
using DayByDay.Assistant.Business.OpenAi.Commands.CreateOpenAiResponse;
using DayByDay.Assistant.Business.OpenAi.Commands.DisconnectChatGpt;
using DayByDay.Assistant.Business.OpenAi.Commands.RemovePlatformKey;
using DayByDay.Assistant.Business.OpenAi.Commands.RestoreOpenAiChoice;
using DayByDay.Assistant.Business.OpenAi.Commands.SavePlatformKey;
using DayByDay.Assistant.Business.OpenAi.Queries.GetOpenAiChoice;
using DayByDay.Assistant.Business.OpenAi.Queries.GetOpenAiStatus;
using DayByDay.Assistant.Business.OpenAi.Queries.ListOpenAiModels;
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

    public async Task<OpenAiModelDto[]> Models(string provider, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OpenAi.Models");
        return await sender.Send(new ListOpenAiModelsQuery(provider), ct);
    }

    public async Task<bool> Configure(OpenAiSettingsRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("OpenAi.Configure");
        return await sender.Send(new ConfigureOpenAiCommand(request), ct);
    }

    public async Task<string> BeginChatGpt(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OpenAi.AuthorizeChatGpt");
        return await sender.Send(new AuthorizeChatGptCommand(), ct);
    }

    public async Task<bool> DisconnectChatGpt(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OpenAi.DisconnectChatGpt");
        return await sender.Send(new DisconnectChatGptCommand(), ct);
    }

    public async Task<bool> SavePlatformKey(OpenAiKeyRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("OpenAi.SavePlatformKey");
        return await sender.Send(new SavePlatformKeyCommand(request), ct);
    }

    public async Task<bool> RemovePlatformKey(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OpenAi.RemovePlatformKey");
        return await sender.Send(new RemovePlatformKeyCommand(), ct);
    }

    public async Task<string> Respond(OpenAiPrompt prompt, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        using var activity = FeatureTelemetry.Start("OpenAi.Respond");
        return await sender.Send(new CreateOpenAiResponseCommand(prompt), ct);
    }

    public async Task<OpenAiChoiceDto> CaptureChoice(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("OpenAi.CaptureChoice");
        return await sender.Send(new GetOpenAiChoiceQuery(), ct);
    }

    public async Task<bool> RestoreChoice(OpenAiChoiceDto choice, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(choice);
        using var activity = FeatureTelemetry.Start("OpenAi.RestoreChoice");
        return await sender.Send(new RestoreOpenAiChoiceCommand(choice), ct);
    }
}
