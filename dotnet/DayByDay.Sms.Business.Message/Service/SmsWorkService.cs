using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Sms.Business.Message.Abstractions;
using DayByDay.Sms.Business.Message.Commands.MaintainSms;
using DayByDay.Sms.Business.Message.Commands.RunSms;
using DayByDay.Sms.Business.Message.Queries.ListSmsUsers;
using MediatR;

namespace DayByDay.Sms.Business.Message.Service;

public sealed class SmsWorkService(ISender sender) : ISmsWorkService
{
    public async Task<bool> Maintain(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("SmsWork.Maintain");
        return await sender.Send(new MaintainSmsCommand(), ct);
    }

    public async Task<Guid[]> Users(bool old, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("SmsWork.Users");
        return await sender.Send(new ListSmsUsersQuery(old), ct);
    }

    public async Task<bool> Run(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("SmsWork.Run");
        return await sender.Send(new RunSmsCommand(), ct);
    }
}
