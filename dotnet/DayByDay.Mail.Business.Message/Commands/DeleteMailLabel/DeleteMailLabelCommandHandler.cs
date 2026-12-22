using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.DeleteMailLabel;

// The provider removes the label from every message. The messages themselves stay in the mailbox.
internal sealed class DeleteMailLabelCommandHandler(Mailboxes mailboxes, MailHistory history)
    : IRequestHandler<DeleteMailLabelCommand, bool>
{
    public async Task<bool> Handle(DeleteMailLabelCommand command, CancellationToken ct)
    {
        var access = await mailboxes.RequireManage(ct);
        var id = MailboxRules.UserLabelId(access, command.Id);
        var before = MailLabels.Fields(await access.Provider.GetLabel(access.Token, id, ct));

        ct.ThrowIfCancellationRequested();
        await access.Provider.DeleteLabel(access.Token, id, ct);
        await history.Record(
            "mail_label_delete",
            new($"mail label={id}", null),
            before
                .Select(pair => new FieldChange(pair.Key, pair.Value, null))
                .Append(new FieldChange("Email label", id, null))
        );
        return true;
    }
}
