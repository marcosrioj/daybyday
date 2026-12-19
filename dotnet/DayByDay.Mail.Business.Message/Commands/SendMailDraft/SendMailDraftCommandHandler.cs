using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.SendMailDraft;

// Read the draft for the log, then send it once. Gmail needs the management permission to send a draft.
internal sealed class SendMailDraftCommandHandler(
    GoogleMail gmail,
    IGoogleMailCredentials credentials,
    MailHistory history
) : IRequestHandler<SendMailDraftCommand, string>
{
    public async Task<string> Handle(SendMailDraftCommand command, CancellationToken ct)
    {
        var request = command.Request;
        MailboxRules.Validate(request);
        var access = await credentials.RequireModify(ct);
        var link = await history.Open(
            request.ListId,
            request.TaskId,
            request.EventId,
            $"gmail draft={request.DraftId}",
            ct
        );
        var draft = await gmail.GetDraft(access.Token, request.DraftId, full: true, ct);
        var snapshot = MailHistory.Snapshot(draft.Message!);

        ct.ThrowIfCancellationRequested();
        var sent = await gmail.SendDraft(access.Token, request.DraftId, ct);
        var fields = new List<FieldChange>
        {
            new("Gmail draft", null, request.DraftId),
            new("From", null, access.Email),
        };
        fields.AddRange(snapshot.Select(pair => new FieldChange(pair.Key, null, pair.Value)));
        if (link.Linked != null)
        {
            fields.Add(link.Linked);
        }
        fields.Add(new("Gmail message", null, sent.Id));
        fields.Add(new("Gmail thread", null, sent.ThreadId));
        await history.Record("mail_draft_send", link, fields);
        return sent.Id;
    }
}
