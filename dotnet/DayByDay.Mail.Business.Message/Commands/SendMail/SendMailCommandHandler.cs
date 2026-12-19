using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.SendMail;

// Send once from the owner's Gmail account. A linked record is read first so its history is exact.
internal sealed class SendMailCommandHandler(
    GoogleMail gmail,
    IGoogleMailCredentials credentials,
    MailHistory history
) : IRequestHandler<SendMailCommand, string>
{
    public async Task<string> Handle(SendMailCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var message = MailRules.Validate(request);
        var access = await credentials.Require(ct);
        var link = await history.Open(request.ListId, request.TaskId, request.EventId, "gmail", ct);

        ct.ThrowIfCancellationRequested();
        var raw = MailMime.Build(
            access.Email,
            message.To,
            message.Cc,
            message.Bcc,
            message.Subject,
            message.Body,
            message.Attachments
        );
        var sent = await gmail.Send(access.Token, raw, ct);
        var fields = MailHistory.Outgoing(
            access.Email,
            message.To,
            message.Cc,
            message.Bcc,
            message.Subject,
            message.Body,
            message.Attachments
        );
        if (link.Linked != null)
        {
            fields.Add(link.Linked);
        }
        fields.Add(new("Gmail message", null, sent.Id));
        fields.Add(new("Gmail thread", null, sent.ThreadId));
        await history.Record("mail_send", link, fields);
        return sent.Id;
    }
}
