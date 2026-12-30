using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Messages.Business.Conversation.Commands.RunMessages;
using DayByDay.Messages.Business.Conversation.Queries.ListBusyUsers;
using DayByDay.Messages.Business.Conversation.Sms.Commands.MaintainSms;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Service;

public sealed class MessageWorkService(ISender sender) : IMessageWorkService
{
    public async Task<bool> Maintain(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("MessageWork.Maintain");
        return await sender.Send(new MaintainSmsCommand(), ct);
    }

    public async Task<Guid[]> Users(bool old, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("MessageWork.Users");
        return await sender.Send(new ListBusyUsersQuery(old), ct);
    }

    public async Task<bool> Run(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("MessageWork.Run");
        return await sender.Send(new RunMessagesCommand(), ct);
    }
}
