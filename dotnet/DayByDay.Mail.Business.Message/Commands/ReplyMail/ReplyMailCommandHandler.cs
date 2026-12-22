using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ReplyMail;

// Reply once in the original conversation. Recipients, subject and threading headers come from the
// original message, read from the mailbox just before sending. A lost response is never retried.
internal sealed class ReplyMailCommandHandler(Mailboxes mailboxes, MailHistory history)
    : IRequestHandler<ReplyMailCommand, string>
{
    public async Task<string> Handle(ReplyMailCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var composed = MailboxRules.Validate(request);
        var access = await mailboxes.Require(ct);
        var link = await history.Open(
            request.ListId,
            request.TaskId,
            request.EventId,
            $"mail message={request.MessageId}",
            ct
        );
        var original = await access.Provider.Get(access.Token, request.MessageId, ct);
        var reply = MailCompose.ForReply(original, access.Email, request.ReplyAll);
        var to = reply.To;
        var cc = reply.Cc.Concat(composed.Cc).Except(to, StringComparer.OrdinalIgnoreCase).ToArray();
        var bcc = composed.Bcc.Except(to.Concat(cc), StringComparer.OrdinalIgnoreCase).ToArray();
        cc = cc.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (to.Length == 0)
        {
            throw MailRules.Invalid("messageId", "The message has no address to reply to.");
        }
        MailRules.Recipients(to, cc, bcc);
        var body = request.Quote ? MailCompose.Quote(composed.Body, original) : composed.Body;

        ct.ThrowIfCancellationRequested();
        var raw = MailMime.Build(
            access.Email,
            to,
            cc,
            bcc,
            reply.Subject,
            body,
            composed.Attachments,
            reply.Headers
        );
        var sent = await access.Provider.Send(access.Token, raw, ct, original.ThreadId);
        // The log keeps the user's own text. The quoted original stays in the mailbox.
        var fields = MailHistory.Outgoing(
            access.Email,
            to,
            cc,
            bcc,
            reply.Subject,
            composed.Body,
            composed.Attachments
        );
        fields.Add(new("In reply to", null, original.Id));
        if (request.Quote)
        {
            fields.Add(new("Quoted text", null, "The original message is quoted below the reply."));
        }
        if (link.Linked != null)
        {
            fields.Add(link.Linked);
        }
        fields.Add(new("Email message", null, sent.Id));
        fields.Add(new("Email thread", null, sent.ThreadId));
        await history.Record("mail_reply", link, fields);
        return sent.Id;
    }
}
