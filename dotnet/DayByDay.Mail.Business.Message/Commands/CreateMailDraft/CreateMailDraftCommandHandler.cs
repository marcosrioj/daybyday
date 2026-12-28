using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.CreateMailDraft;

// Save a draft without sending it. A reply draft joins the original conversation.
internal sealed class CreateMailDraftCommandHandler(Mailboxes mailboxes, MailFiles files, MailHistory history)
    : IRequestHandler<CreateMailDraftCommand, string>
{
    public async Task<string> Handle(CreateMailDraftCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var (draft, subject) = MailboxRules.Validate(request);
        var access = await mailboxes.RequireManage(ct);
        var link = await history.Open(request.ListId, request.TaskId, request.EventId, "mail", ct);
        var to = draft.To;
        KeyValuePair<string, string>[] headers = [];
        string? thread = null;
        if (request.ReplyToMessageId is { } replyTo)
        {
            var original = await access.Provider.Get(access.Token, replyTo, ct);
            var reply = MailCompose.ForReply(original, access.Email, all: false);
            subject = reply.Subject;
            headers = reply.Headers;
            thread = original.ThreadId;
            if (to.Length == 0)
            {
                to = reply.To.Except(draft.Cc.Concat(draft.Bcc), StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }
        MailRules.Recipients(to, draft.Cc, draft.Bcc);
        var attached = await files.Read(access, draft.Attachments, files.Current, command.MissingScope, ct);

        ct.ThrowIfCancellationRequested();
        var raw = MailMime.Build(
            access.Email,
            to,
            draft.Cc,
            draft.Bcc,
            subject!,
            draft.Body,
            attached,
            headers
        );
        var id = await access.Provider.CreateDraft(access.Token, raw, thread, ct);
        var fields = MailHistory.Outgoing(
            access.Email,
            to,
            draft.Cc,
            draft.Bcc,
            subject!,
            draft.Body,
            attached
        );
        if (request.ReplyToMessageId != null)
        {
            fields.Add(new("In reply to", null, request.ReplyToMessageId));
        }
        if (link.Linked != null)
        {
            fields.Add(link.Linked);
        }
        fields.Add(new("Email draft", null, id));
        await history.Record(
            "mail_draft_create",
            link.Linked == null ? link with { Target = $"mail draft={id}" } : link,
            fields
        );
        return id;
    }
}
