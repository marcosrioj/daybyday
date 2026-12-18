using System.Text.Json;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.WebAuthn;
using DayByDay.Security.Business.WebAuthn.Abstractions;
using DayByDay.Security.Business.WebAuthn.Commands.ConfigureFactor;
using DayByDay.Security.Business.WebAuthn.Queries.GetAssertionOptions;
using DayByDay.Security.Business.WebAuthn.Queries.GetFactorStatus;
using DayByDay.Security.Business.WebAuthn.Queries.GetRegistrationOptions;
using MediatR;

namespace DayByDay.Security.Business.WebAuthn.Service;

public sealed class WebAuthnService(ISender sender) : IWebAuthnService
{
    public async Task<WebAuthnStatusDto> Status(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("WebAuthn.Status");
        return await sender.Send(new WebAuthnGetFactorStatusQuery(), ct);
    }

    public async Task<WebAuthnOptionsDto> Options(
        WebAuthnOptionsRequestDto request,
        string? sessionToken,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("WebAuthn.Options");
        return await sender.Send(
            new WebAuthnGetAssertionOptionsQuery { Request = request, SessionToken = sessionToken },
            ct
        );
    }

    public async Task<JsonElement> RegisterOptions(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("WebAuthn.RegisterOptions");
        return await sender.Send(new WebAuthnGetRegistrationOptionsQuery(), ct);
    }

    public async Task<bool> Configure(
        WebAuthnConfigureRequestDto request,
        string? sessionToken,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("WebAuthn.Configure");
        return await sender.Send(
            new WebAuthnConfigureFactorCommand { Request = request, SessionToken = sessionToken },
            ct
        );
    }
}
