using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using DayByDay.Messages.Business.Conversation.Sms.Commands.CheckSmsVerification;
using DayByDay.Messages.Business.Conversation.Sms.Commands.ConfigureSmsPhone;
using DayByDay.Messages.Business.Conversation.Sms.Commands.DisconnectSmsPhone;
using DayByDay.Messages.Business.Conversation.Sms.Commands.RecordSmsConsent;
using DayByDay.Messages.Business.Conversation.Sms.Commands.ResendSmsVerification;
using DayByDay.Messages.Business.Conversation.Sms.Commands.SimulateSms;
using DayByDay.Messages.Business.Conversation.Sms.Commands.StartSmsVerification;
using DayByDay.Messages.Business.Conversation.Sms.Queries.GetSmsStatus;
using DayByDay.Messages.Business.Conversation.Sms.Queries.ListSmsConsents;
using DayByDay.Models.Messages.Dtos.Sms;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Service;

public sealed class SmsService(ISender sender) : ISmsService
{
    public async Task<SmsStatusDto> Status(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.Status");
        return await sender.Send(new GetSmsStatusQuery(), ct);
    }

    public async Task<Guid> StartVerification(SmsVerificationRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.StartVerification");
        return await sender.Send(new StartSmsVerificationCommand(request), ct);
    }

    public async Task<bool> ResendVerification(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.ResendVerification");
        return await sender.Send(new ResendSmsVerificationCommand(id), ct);
    }

    public async Task<bool> CheckVerification(
        Guid id,
        SmsVerificationCheckRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.CheckVerification");
        return await sender.Send(new CheckSmsVerificationCommand(id, request.Code, request.Zone), ct);
    }

    public async Task<bool> Disconnect(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.Disconnect");
        return await sender.Send(new DisconnectSmsPhoneCommand(), ct);
    }

    public async Task<bool> Configure(SmsSettingsRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.Configure");
        return await sender.Send(new ConfigureSmsPhoneCommand(request), ct);
    }

    public async Task<SmsConsentDto[]> Consents(Guid participantId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.Consents");
        return await sender.Send(new ListSmsConsentsQuery(participantId), ct);
    }

    public async Task<Guid> RecordConsent(
        Guid participantId,
        SmsConsentRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.RecordConsent");
        return await sender.Send(new RecordSmsConsentCommand(participantId, request), ct);
    }

    public async Task<bool> Simulate(SmsSimulationRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.Simulate");
        return await sender.Send(new SimulateSmsCommand(request), ct);
    }
}
