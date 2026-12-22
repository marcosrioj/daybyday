using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.Integrations;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.Integrations.Commands.BeginConsent;
using DayByDay.Security.Business.Session.Integrations.Commands.DisconnectIntegration;
using DayByDay.Security.Business.Session.Integrations.Queries.GetIntegrations;
using MediatR;

namespace DayByDay.Security.Business.Session.Integrations.Service;

internal sealed class IntegrationService(ISender sender) : IIntegrationService
{
    public async Task<IntegrationDto[]> List(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Integrations.List");
        return await sender.Send(new GetIntegrationsQuery(), ct);
    }

    public async Task<string> Connect(string provider, string browser, string origin, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Integrations.Connect");
        return await sender.Send(
            new BeginConsentCommand(provider, ConsentPurpose.Connect, browser, origin, null),
            ct
        );
    }

    public async Task<bool> Disconnect(string provider, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Integrations.Disconnect");
        return await sender.Send(new DisconnectIntegrationCommand(provider), ct);
    }
}
