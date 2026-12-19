using DayByDay.Assistant.Business.ChatGpt.Abstractions;
using DayByDay.Assistant.Business.ChatGpt.Commands.AuthorizeChatGpt;
using DayByDay.Assistant.Business.ChatGpt.Commands.ConfigureChatGpt;
using DayByDay.Assistant.Business.ChatGpt.Commands.CreateChatGptResponse;
using DayByDay.Assistant.Business.ChatGpt.Commands.DisconnectChatGpt;
using DayByDay.Assistant.Business.ChatGpt.Queries.GetChatGptStatus;
using DayByDay.Assistant.Business.ChatGpt.Queries.ListChatGptModels;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Assistant.Dtos.ChatGpt;
using MediatR;

namespace DayByDay.Assistant.Business.ChatGpt.Service;

public sealed class ChatGptService(ISender sender) : IChatGptService
{
    public async Task<ChatGptStatusDto> Status(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("ChatGpt.Status");
        return await sender.Send(new GetChatGptStatusQuery(), ct);
    }

    public async Task<ChatGptModelDto[]> Models(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("ChatGpt.Models");
        return await sender.Send(new ListChatGptModelsQuery(), ct);
    }

    public async Task<string> Begin(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("ChatGpt.Authorize");
        return await sender.Send(new AuthorizeChatGptCommand(), ct);
    }

    public async Task<bool> Configure(ChatGptSettingsRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("ChatGpt.Configure");
        return await sender.Send(new ConfigureChatGptCommand(request), ct);
    }

    public async Task<bool> Disconnect(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("ChatGpt.Disconnect");
        return await sender.Send(new DisconnectChatGptCommand(), ct);
    }

    public async Task<string> Respond(ChatGptPrompt prompt, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        using var activity = FeatureTelemetry.Start("ChatGpt.Respond");
        return await sender.Send(new CreateChatGptResponseCommand(prompt), ct);
    }
}
