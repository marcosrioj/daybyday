using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.SendMailDraft;

// Read the draft for the log, then send it once. Sending a draft needs the permission to manage mail.
internal sealed class SendMailDraftCommandHandler(Mailboxes mailboxes, MailHistory history)
    : IRequestHandler<SendMailDraftCommand, string>
{
    public async Task<string> Handle(SendMailDraftCommand command, CancellationToken ct)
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
        var draft = await access.Provider.GetDraft(access.Token, request.DraftId, full: true, ct);
        var snapshot = MailHistory.Snapshot(draft.Message!);

        ct.ThrowIfCancellationRequested();
        var sent = await access.Provider.SendDraft(access.Token, request.DraftId, ct);
        var fields = new List<FieldChange>
        {
            new("Email draft", null, request.DraftId),
            new("From", null, access.Email),
        };
        fields.AddRange(snapshot.Select(pair => new FieldChange(pair.Key, null, pair.Value)));
        if (link.Linked != null)
        {
            fields.Add(link.Linked);
        }
        fields.Add(new("Email message", null, sent.Id));
        fields.Add(new("Email thread", null, sent.ThreadId));
        await history.Record("mail_draft_send", link, fields);
        return sent.Id;
    }
}
