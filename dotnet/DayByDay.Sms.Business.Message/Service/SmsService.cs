using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Sms.Business.Message.Abstractions;
using DayByDay.Sms.Business.Message.Commands.BlockSmsParticipant;
using DayByDay.Sms.Business.Message.Commands.ChangeSmsThread;
using DayByDay.Sms.Business.Message.Commands.CheckSmsVerification;
using DayByDay.Sms.Business.Message.Commands.ConfigureSmsPhone;
using DayByDay.Sms.Business.Message.Commands.CreateSmsDraft;
using DayByDay.Sms.Business.Message.Commands.DecideSmsSuggestion;
using DayByDay.Sms.Business.Message.Commands.DeleteSmsDraft;
using DayByDay.Sms.Business.Message.Commands.DisconnectSmsPhone;
using DayByDay.Sms.Business.Message.Commands.LinkSmsThread;
using DayByDay.Sms.Business.Message.Commands.RecordSmsConsent;
using DayByDay.Sms.Business.Message.Commands.RemoveSmsParticipant;
using DayByDay.Sms.Business.Message.Commands.ReplySmsThread;
using DayByDay.Sms.Business.Message.Commands.ResendSmsVerification;
using DayByDay.Sms.Business.Message.Commands.ReviewSmsMessage;
using DayByDay.Sms.Business.Message.Commands.RunSms;
using DayByDay.Sms.Business.Message.Commands.SendSmsDraft;
using DayByDay.Sms.Business.Message.Commands.SetSmsReminder;
using DayByDay.Sms.Business.Message.Commands.SimulateSms;
using DayByDay.Sms.Business.Message.Commands.StartSmsVerification;
using DayByDay.Sms.Business.Message.Commands.UpdateSmsDraft;
using DayByDay.Sms.Business.Message.Commands.UpdateSmsParticipant;
using DayByDay.Sms.Business.Message.Queries.GetSmsDelivery;
using DayByDay.Sms.Business.Message.Queries.GetSmsDraft;
using DayByDay.Sms.Business.Message.Queries.GetSmsItem;
using DayByDay.Sms.Business.Message.Queries.GetSmsPreview;
using DayByDay.Sms.Business.Message.Queries.GetSmsStatus;
using DayByDay.Sms.Business.Message.Queries.GetSmsThread;
using DayByDay.Sms.Business.Message.Queries.ListSmsConsents;
using DayByDay.Sms.Business.Message.Queries.ListSmsReviews;
using DayByDay.Sms.Business.Message.Queries.ListSmsThreads;
using MediatR;

namespace DayByDay.Sms.Business.Message.Service;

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

    public async Task<SmsItemDto> Item(string itemKind, string itemId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.Item");
        return await sender.Send(new GetSmsItemQuery(itemKind, itemId), ct);
    }

    public async Task<bool> SetReminder(
        string itemKind,
        string itemId,
        SmsReminderRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.SetReminder");
        return await sender.Send(new SetSmsReminderCommand(itemKind, itemId, request), ct);
    }

    public async Task<SmsPreviewResultDto> Preview(SmsPreviewRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.Preview");
        return await sender.Send(new GetSmsPreviewQuery(request), ct);
    }

    public async Task<bool> UpdateParticipant(
        Guid id,
        SmsParticipantUpdateRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.UpdateParticipant");
        return await sender.Send(new UpdateSmsParticipantCommand(id, request), ct);
    }

    public async Task<bool> RemoveParticipant(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.RemoveParticipant");
        return await sender.Send(new RemoveSmsParticipantCommand(id), ct);
    }

    public async Task<bool> BlockParticipant(Guid id, SmsBlockRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.BlockParticipant");
        return await sender.Send(new BlockSmsParticipantCommand(id, request.Blocked), ct);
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

    public async Task<SmsThreadPageDto> Threads(SmsThreadQueryDto query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        using var activity = FeatureTelemetry.Start("Sms.Threads");
        return await sender.Send(new ListSmsThreadsQuery(query), ct);
    }

    public async Task<SmsThreadDto> Thread(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.Thread");
        return await sender.Send(new GetSmsThreadQuery(id), ct);
    }

    public async Task<bool> ChangeThread(Guid id, SmsThreadChangeRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.ChangeThread");
        return await sender.Send(new ChangeSmsThreadCommand(id, request), ct);
    }

    public async Task<bool> LinkThread(
        Guid id,
        string itemKind,
        string itemId,
        SmsLinkRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.LinkThread");
        return await sender.Send(new LinkSmsThreadCommand(id, itemKind, itemId, request.Linked), ct);
    }

    public async Task<SmsSendResultDto> Reply(Guid id, SmsReplyRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.Reply");
        return await sender.Send(new ReplySmsThreadCommand(id, request), ct);
    }

    public async Task<SmsReviewPageDto> Reviews(int offset, int limit, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.Reviews");
        return await sender.Send(new ListSmsReviewsQuery(offset, limit), ct);
    }

    public async Task<bool> ReviewMessage(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.ReviewMessage");
        return await sender.Send(new ReviewSmsMessageCommand(id), ct);
    }

    public async Task<bool> DecideSuggestion(
        Guid messageId,
        SmsSuggestionRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.DecideSuggestion");
        return await sender.Send(
            new DecideSmsSuggestionCommand(messageId, request.Apply, request.Version),
            ct
        );
    }

    public async Task<SmsDeliveryDto> Delivery(Guid messageId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.Delivery");
        return await sender.Send(new GetSmsDeliveryQuery(messageId), ct);
    }

    public async Task<SmsDraftResultDto> CreateDraft(SmsDraftRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.CreateDraft");
        return await sender.Send(new CreateSmsDraftCommand(request), ct);
    }

    public async Task<SmsDraftDto> Draft(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.Draft");
        return await sender.Send(new GetSmsDraftQuery(id), ct);
    }

    public async Task<SmsDraftResultDto> UpdateDraft(
        Guid id,
        SmsDraftUpdateRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.UpdateDraft");
        return await sender.Send(new UpdateSmsDraftCommand(id, request), ct);
    }

    public async Task<bool> DeleteDraft(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.DeleteDraft");
        return await sender.Send(new DeleteSmsDraftCommand(id), ct);
    }

    public async Task<SmsSendResultDto> SendDraft(Guid id, SmsSendRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.SendDraft");
        return await sender.Send(new SendSmsDraftCommand(id, request.Approval), ct);
    }

    public async Task<bool> Run(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Sms.Run");
        return await sender.Send(new RunSmsCommand(), ct);
    }

    public async Task<bool> Simulate(SmsSimulationRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Sms.Simulate");
        return await sender.Send(new SimulateSmsCommand(request), ct);
    }
}
