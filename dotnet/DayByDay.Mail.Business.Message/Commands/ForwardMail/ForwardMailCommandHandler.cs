using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Recording;
using DayByDay.Models.Mail.Constants;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ForwardMail;

// Forward once with the original headers, text and, by default, its files. The 10-file and 10 MiB bounds
// cover the original files and any added ones together. A lost response is never retried.
internal sealed class ForwardMailCommandHandler(
    GoogleMail gmail,
    IGoogleMailCredentials credentials,
    MailHistory history
) : IRequestHandler<ForwardMailCommand, string>
{
    public async Task<string> Handle(ForwardMailCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var composed = MailboxRules.Validate(request);
        var access = await credentials.Require(ct);
        var link = await history.Open(
            request.ListId,
            request.TaskId,
            request.EventId,
            $"gmail message={request.MessageId}",
            ct
        );
        var original = await gmail.Get(access.Token, request.MessageId, ct);
        var added = composed.Attachments;
        var copied = request.IncludeAttachments
            ? await MailCompose.Files(
                gmail,
                access.Token,
                original,
                MailLimits.MaxAttachmentBytes - added.Sum(file => (long)file.Data.Length),
                ct
            )
            : [];
        MailRules.Attachment[] files = [.. copied, .. added];
        if (files.Length > MailLimits.MaxAttachments)
        {
            throw MailRules.TooLarge();
        }
        var subject = MailCompose.ForwardSubject(original);
        var body = MailCompose.Forwarded(composed.Body, original);

        ct.ThrowIfCancellationRequested();
        var raw = MailMime.Build(access.Email, composed.To, composed.Cc, composed.Bcc, subject, body, files);
        var sent = await gmail.Send(access.Token, raw, ct);
        // The log keeps the owner's note. The forwarded text stays in Gmail.
        var fields = MailHistory.Outgoing(
            access.Email,
            composed.To,
            composed.Cc,
            composed.Bcc,
            subject,
            composed.Body,
            files
        );
        fields.Add(new("Forwarded message", null, original.Id));
        if (link.Linked != null)
        {
            fields.Add(link.Linked);
        }
        fields.Add(new("Gmail message", null, sent.Id));
        fields.Add(new("Gmail thread", null, sent.ThreadId));
        await history.Record("mail_forward", link, fields);
        return sent.Id;
    }
}
