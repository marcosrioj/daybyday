using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.SendMail;

// Send once from the user's mailbox. A linked record is read first so its history is exact.
internal sealed class SendMailCommandHandler(Mailboxes mailboxes, MailFiles files, MailHistory history)
    : IRequestHandler<SendMailCommand, string>
{
    public async Task<string> Handle(SendMailCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var message = MailRules.Validate(request);
        var access = await mailboxes.Require(ct);
        var link = await history.Open(request.ListId, request.TaskId, request.EventId, "mail", ct);
        var attached = await files.Read(access, message.Attachments, files.Current, command.MissingScope, ct);

        ct.ThrowIfCancellationRequested();
        var raw = MailMime.Build(
            access.Email,
            message.To,
            message.Cc,
            message.Bcc,
            message.Subject,
            message.Body,
            attached
        );
        var sent = await access.Provider.Send(access.Token, raw, ct);
        var fields = MailHistory.Outgoing(
            access.Email,
            message.To,
            message.Cc,
            message.Bcc,
            message.Subject,
            message.Body,
            attached
        );
        if (link.Linked != null)
        {
            fields.Add(link.Linked);
        }
        fields.Add(new("Email message", null, sent.Id));
        fields.Add(new("Email thread", null, sent.ThreadId));
        await history.Record("mail_send", link, fields);
        return sent.Id;
    }
}
