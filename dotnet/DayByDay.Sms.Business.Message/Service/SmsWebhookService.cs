using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Sms.Business.Message.Abstractions;
using DayByDay.Sms.Business.Message.Commands.ReceiveSms;
using DayByDay.Sms.Business.Message.Commands.ReportSmsStatus;
using MediatR;

namespace DayByDay.Sms.Business.Message.Service;

public sealed class SmsWebhookService(ISender sender) : ISmsWebhookService
{
    public async Task<bool> Receive(SmsCallback callback, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(callback);
        using var activity = FeatureTelemetry.Start("SmsWebhook.Receive");
        return await sender.Send(new ReceiveSmsCommand(callback), ct);
    }

    public async Task<bool> Report(SmsCallback callback, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(callback);
        using var activity = FeatureTelemetry.Start("SmsWebhook.Report");
        return await sender.Send(new ReportSmsStatusCommand(callback), ct);
    }
}
