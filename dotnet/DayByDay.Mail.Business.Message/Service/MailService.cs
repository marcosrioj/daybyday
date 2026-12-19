using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Commands.ConfigureMail;
using DayByDay.Mail.Business.Message.Commands.ReceiveMail;
using DayByDay.Mail.Business.Message.Commands.SendMail;
using DayByDay.Mail.Business.Message.Commands.StartMailWatch;
using DayByDay.Mail.Business.Message.Commands.StopMailWatch;
using DayByDay.Mail.Business.Message.Queries.GetMailStatus;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Service;

public sealed class MailService(ISender sender) : IMailService
{
    public async Task<MailStatusDto> Status(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mail.Status");
        return await sender.Send(new GetMailStatusQuery(), ct);
    }

    public async Task<string> SendMessage(MailSendRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.Send");
        return await sender.Send(new SendMailCommand(request), ct);
    }

    public async Task<bool> Configure(MailSettingsRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.Configure");
        return await sender.Send(new ConfigureMailCommand(request), ct);
    }

    public async Task<bool> Watch(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mail.Watch");
        return await sender.Send(new StartMailWatchCommand(), ct);
    }

    public async Task<bool> StopWatch(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mail.StopWatch");
        return await sender.Send(new StopMailWatchCommand(), ct);
    }

    public async Task<bool> Receive(MailPushRequestDto request, string? authorization, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.Receive");
        return await sender.Send(new ReceiveMailCommand(request, authorization), ct);
    }
}
