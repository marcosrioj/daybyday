using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.UpdateMailDraft;

// Replace a draft's recipients, text and files. Its conversation, reply headers and, unless replaced,
// subject stay. The log compares the draft before and after the change.
internal sealed class UpdateMailDraftCommandHandler(Mailboxes mailboxes, MailFiles files, MailHistory history)
    : IRequestHandler<UpdateMailDraftCommand, bool>
{
    public async Task<bool> Handle(UpdateMailDraftCommand command, CancellationToken ct)
    {
        var id = MailboxRules.DraftId(command.Id);
        var request = command.Request;
        var (draft, subject) = MailboxRules.Validate(request);
        var access = await mailboxes.RequireManage(ct);
        var link = await history.Open(
            request.ListId,
            request.TaskId,
            request.EventId,
            $"mail draft={id}",
            ct
        );
        var current = (await access.Provider.GetDraft(access.Token, id, full: true, ct)).Message!;
        var before = MailHistory.Snapshot(current);
        subject ??= before["Subject"] ?? "";
        var attached = await files.Read(access, draft.Attachments, files.Current, command.MissingScope, ct);

        ct.ThrowIfCancellationRequested();
        var raw = MailMime.Build(
            access.Email,
            draft.To,
            draft.Cc,
            draft.Bcc,
            subject,
            draft.Body,
            attached,
            MailCompose.KeepThreading(current.Payload)
        );
        await access.Provider.UpdateDraft(access.Token, id, raw, current.ThreadId, ct);
        var after = new Dictionary<string, string?>
        {
            ["To"] = MailHistory.Recipients(draft.To),
            ["Cc"] = MailHistory.Recipients(draft.Cc),
            ["Bcc"] = MailHistory.Recipients(draft.Bcc),
            ["Subject"] = subject.Length == 0 ? null : subject,
            ["Body"] = draft.Body.Length == 0 ? null : draft.Body,
            ["Attachments"] = MailHistory.Files(attached),
        };
        var fields = new List<FieldChange> { new("Email draft", null, id) };
        fields.AddRange(before.Select(pair => new FieldChange(pair.Key, pair.Value, after[pair.Key])));
        if (link.Linked != null)
        {
            fields.Add(link.Linked);
        }
        await history.Record("mail_draft_update", link, fields);
        return true;
    }
}
