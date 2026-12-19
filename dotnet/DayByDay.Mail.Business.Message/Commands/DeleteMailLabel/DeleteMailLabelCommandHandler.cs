using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.DeleteMailLabel;

// Gmail removes the label from every message. The messages themselves stay in the mailbox.
internal sealed class DeleteMailLabelCommandHandler(
    GoogleMail gmail,
    IGoogleMailCredentials credentials,
    MailHistory history
) : IRequestHandler<DeleteMailLabelCommand, bool>
{
    public async Task<bool> Handle(DeleteMailLabelCommand command, CancellationToken ct)
    {
        var id = MailboxRules.UserLabelId(command.Id);
        var access = await credentials.RequireModify(ct);
        var before = MailLabels.Fields(await gmail.GetLabel(access.Token, id, ct));

        ct.ThrowIfCancellationRequested();
        await gmail.DeleteLabel(access.Token, id, ct);
        await history.Record(
            "mail_label_delete",
            new($"gmail label={id}", null),
            before
                .Select(pair => new FieldChange(pair.Key, pair.Value, null))
                .Append(new FieldChange("Gmail label", id, null))
        );
        return true;
    }
}
