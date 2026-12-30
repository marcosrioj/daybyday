using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Messages.Business.Conversation.Email.Commands.ReceiveEmail;
using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Service;

public sealed class EmailWebhookService(ISender sender) : IEmailWebhookService
{
    public async Task<bool> Receive(EmailPushRequestDto request, string? authorization, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("EmailWebhook.Receive");
        return await sender.Send(new ReceiveEmailCommand(request, authorization), ct);
    }
}
