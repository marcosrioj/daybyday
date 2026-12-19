using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.CreateMailDraft;

// Save a draft without sending it. A reply draft joins the original conversation.
internal sealed class CreateMailDraftCommandHandler(
    GoogleMail gmail,
    IGoogleMailCredentials credentials,
    MailHistory history
) : IRequestHandler<CreateMailDraftCommand, string>
{
    public async Task<string> Handle(CreateMailDraftCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var (draft, subject) = MailboxRules.Validate(request);
        var access = await credentials.RequireModify(ct);
        var link = await history.Open(request.ListId, request.TaskId, request.EventId, "gmail", ct);
        var to = draft.To;
        KeyValuePair<string, string>[] headers = [];
        string? thread = null;
        if (request.ReplyToMessageId is { } replyTo)
        {
            var original = await gmail.Get(access.Token, replyTo, ct);
            var reply = MailCompose.ForReply(original, access.Email, all: false);
            subject = reply.Subject;
            headers = reply.Headers;
            thread = original.ThreadId;
            if (to.Length == 0)
            {
                to = reply.To.Except(draft.Cc.Concat(draft.Bcc), StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }
        if (!MailRules.Distinct(to, draft.Cc, draft.Bcc))
        {
            throw MailRules.Invalid();
        }

        ct.ThrowIfCancellationRequested();
        var raw = MailMime.Build(
            access.Email,
            to,
            draft.Cc,
            draft.Bcc,
            subject!,
            draft.Body,
            draft.Attachments,
            headers
        );
        var id = await gmail.CreateDraft(access.Token, raw, thread, ct);
        var fields = MailHistory.Outgoing(
            access.Email,
            to,
            draft.Cc,
            draft.Bcc,
            subject!,
            draft.Body,
            draft.Attachments
        );
        if (request.ReplyToMessageId != null)
        {
            fields.Add(new("In reply to", null, request.ReplyToMessageId));
        }
        if (link.Linked != null)
        {
            fields.Add(link.Linked);
        }
        fields.Add(new("Gmail draft", null, id));
        await history.Record(
            "mail_draft_create",
            link.Linked == null ? link with { Target = $"gmail draft={id}" } : link,
            fields
        );
        return id;
    }
}
