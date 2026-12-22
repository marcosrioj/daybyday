using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.DeleteMailDraft;

// A deleted draft is gone for good. The log keeps the draft's recipients, subject, text and file names.
internal sealed class DeleteMailDraftCommandHandler(Mailboxes mailboxes, MailHistory history)
    : IRequestHandler<DeleteMailDraftCommand, bool>
{
    public async Task<bool> Handle(DeleteMailDraftCommand command, CancellationToken ct)
    {
        var request = command.Request;
        MailboxRules.Validate(request);
        var access = await mailboxes.RequireManage(ct);
        var link = await history.Open(
            request.ListId,
            request.TaskId,
            request.EventId,
            $"mail draft={request.DraftId}",
            ct
        );
        var current = await access.Provider.GetDraft(access.Token, request.DraftId, full: true, ct);
        var before = MailHistory.Snapshot(current.Message!);

        ct.ThrowIfCancellationRequested();
        await access.Provider.DeleteDraft(access.Token, request.DraftId, ct);
        var fields = new List<FieldChange> { new("Email draft", request.DraftId, null) };
        fields.AddRange(before.Select(pair => new FieldChange(pair.Key, pair.Value, null)));
        if (link.Linked != null)
        {
            fields.Add(link.Linked);
        }
        await history.Record("mail_draft_delete", link, fields);
        return true;
    }
}
