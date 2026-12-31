using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Messages.Business.Conversation.Commands.ChangeMessageAi;
using DayByDay.Messages.Business.Conversation.Commands.ChangeMessageRetention;
using DayByDay.Messages.Business.Conversation.Commands.RestoreMessageChoices;
using DayByDay.Messages.Business.Conversation.Queries.GetMessageActivity;
using DayByDay.Messages.Business.Conversation.Queries.GetMessageAi;
using DayByDay.Messages.Business.Conversation.Queries.ListMessageChoices;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Settings;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Service;

public sealed class MessageSettingsService(ISender sender) : IMessageSettingsService
{
    public async Task<bool> ChangeRetention(MessageRetentionRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("MessageSettings.ChangeRetention");
        return await sender.Send(new ChangeMessageRetentionCommand(request), ct);
    }

    public async Task<MessageAiDto> Ai(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("MessageSettings.Ai");
        return await sender.Send(new GetMessageAiQuery(), ct);
    }

    public async Task<bool> ChangeAi(MessageAiRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("MessageSettings.ChangeAi");
        return await sender.Send(new ChangeMessageAiCommand(request), ct);
    }

    public async Task<MessageChoiceDto[]> Choices(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("MessageSettings.Choices");
        return await sender.Send(new ListMessageChoicesQuery(), ct);
    }

    public async Task<bool> RestoreChoices(MessageChoiceDto[] choices, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(choices);
        using var activity = FeatureTelemetry.Start("MessageSettings.RestoreChoices");
        return await sender.Send(new RestoreMessageChoicesCommand(choices), ct);
    }

    public async Task<MessageActivityDto> Activity(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("MessageSettings.Activity");
        return await sender.Send(new GetMessageActivityQuery(), ct);
    }
}
