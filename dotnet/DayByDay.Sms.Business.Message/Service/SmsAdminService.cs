using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Sms.Dtos.Admin;
using DayByDay.Sms.Business.Message.Abstractions;
using DayByDay.Sms.Business.Message.Commands.AssignSmsLine;
using DayByDay.Sms.Business.Message.Commands.CreateSmsLine;
using DayByDay.Sms.Business.Message.Commands.EndSmsAssignment;
using DayByDay.Sms.Business.Message.Commands.MaintainSms;
using DayByDay.Sms.Business.Message.Commands.RecordSmsCharge;
using DayByDay.Sms.Business.Message.Commands.ReleaseSmsInstallation;
using DayByDay.Sms.Business.Message.Commands.UpdateSmsLine;
using DayByDay.Sms.Business.Message.Queries.GetSmsAdmin;
using MediatR;

namespace DayByDay.Sms.Business.Message.Service;

public sealed class SmsAdminService(ISender sender) : ISmsAdminService
{
    public async Task<SmsAdminDto> Overview(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("SmsAdmin.Overview");
        return await sender.Send(new GetSmsAdminQuery(), ct);
    }

    public async Task<Guid> CreateLine(SmsLineRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("SmsAdmin.CreateLine");
        return await sender.Send(new CreateSmsLineCommand(request), ct);
    }

    public async Task<bool> UpdateLine(Guid id, SmsLineUpdateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("SmsAdmin.UpdateLine");
        return await sender.Send(new UpdateSmsLineCommand(id, request), ct);
    }

    public async Task<bool> AssignLine(Guid id, SmsAssignmentRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("SmsAdmin.AssignLine");
        return await sender.Send(new AssignSmsLineCommand(id, request), ct);
    }

    public async Task<bool> EndAssignment(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("SmsAdmin.EndAssignment");
        return await sender.Send(new EndSmsAssignmentCommand(id), ct);
    }

    public async Task<bool> Release(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("SmsAdmin.Release");
        return await sender.Send(new ReleaseSmsInstallationCommand(), ct);
    }

    public async Task<bool> RecordCharge(SmsChargeRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("SmsAdmin.RecordCharge");
        return await sender.Send(new RecordSmsChargeCommand(request), ct);
    }

    public async Task<bool> Maintain(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("SmsAdmin.Maintain");
        return await sender.Send(new MaintainSmsCommand(), ct);
    }
}
