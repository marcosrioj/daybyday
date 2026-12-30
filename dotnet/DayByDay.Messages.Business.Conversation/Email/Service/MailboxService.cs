using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Messages.Business.Conversation.Email.Commands.CancelMailboxImport;
using DayByDay.Messages.Business.Conversation.Email.Commands.ChangeInMailbox;
using DayByDay.Messages.Business.Conversation.Email.Commands.CheckMailbox;
using DayByDay.Messages.Business.Conversation.Email.Commands.ClearMailbox;
using DayByDay.Messages.Business.Conversation.Email.Commands.CreateEmailLabel;
using DayByDay.Messages.Business.Conversation.Email.Commands.DeleteEmailLabel;
using DayByDay.Messages.Business.Conversation.Email.Commands.KeepMailbox;
using DayByDay.Messages.Business.Conversation.Email.Commands.ModifyEmail;
using DayByDay.Messages.Business.Conversation.Email.Commands.StartMailboxImport;
using DayByDay.Messages.Business.Conversation.Email.Commands.TrashEmail;
using DayByDay.Messages.Business.Conversation.Email.Commands.UpdateEmailLabel;
using DayByDay.Messages.Business.Conversation.Email.Queries.FindEmail;
using DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailAttachment;
using DayByDay.Messages.Business.Conversation.Email.Queries.ListEmailLabels;
using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Service;

public sealed class MailboxService(ISender sender) : IMailboxService
{
    public async Task<bool> Keep(Guid accountId, MailboxKeepRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mailbox.Keep");
        return await sender.Send(new KeepMailboxCommand(accountId, request), ct);
    }

    public async Task<bool> Check(Guid accountId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mailbox.Check");
        return await sender.Send(new CheckMailboxCommand(accountId), ct);
    }

    public async Task<Guid> StartImport(Guid accountId, MailboxImportRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mailbox.StartImport");
        return await sender.Send(new StartMailboxImportCommand(accountId, request), ct);
    }

    public async Task<bool> CancelImport(Guid accountId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mailbox.CancelImport");
        return await sender.Send(new CancelMailboxImportCommand(accountId), ct);
    }

    public async Task<bool> Clear(Guid accountId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mailbox.Clear");
        return await sender.Send(new ClearMailboxCommand(accountId), ct);
    }

    public async Task<bool> Change(Guid messageId, MailboxChangeRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mailbox.Change");
        return await sender.Send(new ChangeInMailboxCommand(messageId, request), ct);
    }

    public async Task<EmailFindDto[]> Find(EmailFindRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mailbox.Find");
        return await sender.Send(new FindEmailQuery(request), ct);
    }

    public async Task<EmailAttachmentContentDto> Attachment(
        Guid? fileId,
        string? remoteId,
        string? partId,
        Guid? accountId,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Mailbox.Attachment");
        return await sender.Send(new GetEmailAttachmentQuery(fileId, remoteId, partId, accountId), ct);
    }

    public async Task<EmailLabelDto[]> Labels(Guid? accountId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mailbox.Labels");
        return await sender.Send(new ListEmailLabelsQuery(accountId), ct);
    }

    public async Task<string> CreateLabel(EmailLabelCreateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mailbox.CreateLabel");
        return await sender.Send(new CreateEmailLabelCommand(request), ct);
    }

    public async Task<bool> UpdateLabel(string id, EmailLabelUpdateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mailbox.UpdateLabel");
        return await sender.Send(new UpdateEmailLabelCommand(id, request), ct);
    }

    public async Task<bool> DeleteLabel(string id, Guid? accountId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Mailbox.DeleteLabel");
        return await sender.Send(new DeleteEmailLabelCommand(id, accountId), ct);
    }

    public async Task<bool> Modify(EmailModifyRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mailbox.Modify");
        return await sender.Send(new ModifyEmailCommand(request), ct);
    }

    public async Task<bool> Trash(EmailTrashRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Mailbox.Trash");
        return await sender.Send(new TrashEmailCommand(request), ct);
    }
}
