using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Commands.ConfigureMail;
using DayByDay.Mail.Business.Message.Commands.CreateMailDraft;
using DayByDay.Mail.Business.Message.Commands.CreateMailLabel;
using DayByDay.Mail.Business.Message.Commands.DeleteMailDraft;
using DayByDay.Mail.Business.Message.Commands.DeleteMailLabel;
using DayByDay.Mail.Business.Message.Commands.ForwardMail;
using DayByDay.Mail.Business.Message.Commands.MarkMailNotificationsRead;
using DayByDay.Mail.Business.Message.Commands.ModifyMail;
using DayByDay.Mail.Business.Message.Commands.ReceiveMail;
using DayByDay.Mail.Business.Message.Commands.ReplyMail;
using DayByDay.Mail.Business.Message.Commands.SendMail;
using DayByDay.Mail.Business.Message.Commands.SendMailDraft;
using DayByDay.Mail.Business.Message.Commands.StartMailWatch;
using DayByDay.Mail.Business.Message.Commands.StopMailWatch;
using DayByDay.Mail.Business.Message.Commands.TrashMail;
using DayByDay.Mail.Business.Message.Commands.UpdateMailDraft;
using DayByDay.Mail.Business.Message.Commands.UpdateMailLabel;
using DayByDay.Mail.Business.Message.Queries.GetMailAttachment;
using DayByDay.Mail.Business.Message.Queries.GetMailDraft;
using DayByDay.Mail.Business.Message.Queries.GetMailMessage;
using DayByDay.Mail.Business.Message.Queries.GetMailStatus;
using DayByDay.Mail.Business.Message.Queries.GetMailThread;
using DayByDay.Mail.Business.Message.Queries.ListMailDrafts;
using DayByDay.Mail.Business.Message.Queries.ListMailLabels;
using DayByDay.Mail.Business.Message.Queries.ListMailNotifications;
using DayByDay.Mail.Business.Message.Queries.SearchMail;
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

    public async Task<MailNotificationDto[]> Notifications(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mail.Notifications");
        return await sender.Send(new ListMailNotificationsQuery(), ct);
    }

    public async Task<bool> MarkNotificationsRead(
        MailNotificationsReadRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.MarkNotificationsRead");
        return await sender.Send(new MarkMailNotificationsReadCommand(request), ct);
    }

    public async Task<string> SendMessage(
        MailSendRequestDto request,
        CancellationToken ct,
        string? missingScope = null
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.Send");
        return await sender.Send(new SendMailCommand(request, missingScope), ct);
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

    public async Task<MailSearchPageDto> Search(MailSearchRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.Search");
        return await sender.Send(new SearchMailQuery(request), ct);
    }

    public async Task<MailMessageDto> GetMessage(string id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mail.GetMessage");
        return await sender.Send(new GetMailMessageQuery(id), ct);
    }

    public async Task<MailThreadDto> GetThread(string id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mail.GetThread");
        return await sender.Send(new GetMailThreadQuery(id), ct);
    }

    public async Task<MailAttachmentContentDto> GetAttachment(
        string messageId,
        string partId,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Mail.GetAttachment");
        return await sender.Send(new GetMailAttachmentQuery(messageId, partId), ct);
    }

    public async Task<MailLabelDto[]> Labels(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mail.Labels");
        return await sender.Send(new ListMailLabelsQuery(), ct);
    }

    public async Task<MailDraftPageDto> Drafts(MailDraftSearchRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.Drafts");
        return await sender.Send(new ListMailDraftsQuery(request), ct);
    }

    public async Task<MailDraftDto> GetDraft(string id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mail.GetDraft");
        return await sender.Send(new GetMailDraftQuery(id), ct);
    }

    public async Task<string> Reply(
        MailReplyRequestDto request,
        CancellationToken ct,
        string? missingScope = null
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.Reply");
        return await sender.Send(new ReplyMailCommand(request, missingScope), ct);
    }

    public async Task<string> Forward(
        MailForwardRequestDto request,
        CancellationToken ct,
        string? missingScope = null
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.Forward");
        return await sender.Send(new ForwardMailCommand(request, missingScope), ct);
    }

    public async Task<string> SendDraft(MailDraftActionRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.SendDraft");
        return await sender.Send(new SendMailDraftCommand(request), ct);
    }

    public async Task<string> CreateDraft(
        MailDraftCreateRequestDto request,
        CancellationToken ct,
        string? missingScope = null
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.CreateDraft");
        return await sender.Send(new CreateMailDraftCommand(request, missingScope), ct);
    }

    public async Task<bool> UpdateDraft(
        string id,
        MailDraftUpdateRequestDto request,
        CancellationToken ct,
        string? missingScope = null
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.UpdateDraft");
        return await sender.Send(new UpdateMailDraftCommand(id, request, missingScope), ct);
    }

    public async Task<bool> DeleteDraft(MailDraftActionRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.DeleteDraft");
        return await sender.Send(new DeleteMailDraftCommand(request), ct);
    }

    public async Task<string> CreateLabel(MailLabelCreateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.CreateLabel");
        return await sender.Send(new CreateMailLabelCommand(request), ct);
    }

    public async Task<bool> UpdateLabel(string id, MailLabelUpdateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.UpdateLabel");
        return await sender.Send(new UpdateMailLabelCommand(id, request), ct);
    }

    public async Task<bool> DeleteLabel(string id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mail.DeleteLabel");
        return await sender.Send(new DeleteMailLabelCommand(id), ct);
    }

    public async Task<bool> Modify(MailModifyRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.Modify");
        return await sender.Send(new ModifyMailCommand(request), ct);
    }

    public async Task<bool> Trash(MailTrashRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mail.Trash");
        return await sender.Send(new TrashMailCommand(request), ct);
    }
}
