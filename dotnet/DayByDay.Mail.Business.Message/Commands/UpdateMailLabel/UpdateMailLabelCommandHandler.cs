using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.UpdateMailLabel;

// Change only the supplied fields of one of the user's labels and log the difference.
internal sealed class UpdateMailLabelCommandHandler(Mailboxes mailboxes, MailHistory history)
    : IRequestHandler<UpdateMailLabelCommand, bool>
{
    public async Task<bool> Handle(UpdateMailLabelCommand command, CancellationToken ct)
    {
        var request = command.Request;
        MailboxRules.Validate(request);
        var access = await mailboxes.RequireManage(ct);
        var id = MailboxRules.UserLabelId(access, command.Id);
        var before = MailLabels.Fields(await access.Provider.GetLabel(access.Token, id, ct));
        var updated = await access.Provider.PatchLabel(
            access.Token,
            id,
            MailLabels.Edit(
                request.Name,
                request.LabelListVisibility,
                request.MessageListVisibility,
                request.BackgroundColor,
                request.TextColor
            ),
            ct
        );
        var after = MailLabels.Fields(updated);
        await history.Record(
            "mail_label_update",
            new($"mail label={id}", null),
            before.Select(pair => new FieldChange(pair.Key, pair.Value, after[pair.Key]))
        );
        return true;
    }
}
