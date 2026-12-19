using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.UpdateMailLabel;

// Change only the supplied fields of one of the owner's labels and log the difference.
internal sealed class UpdateMailLabelCommandHandler(
    GoogleMail gmail,
    IGoogleMailCredentials credentials,
    MailHistory history
) : IRequestHandler<UpdateMailLabelCommand, bool>
{
    public async Task<bool> Handle(UpdateMailLabelCommand command, CancellationToken ct)
    {
        var id = MailboxRules.UserLabelId(command.Id);
        var request = command.Request;
        MailboxRules.Validate(request);
        var access = await credentials.RequireModify(ct);
        var before = MailLabels.Fields(await gmail.GetLabel(access.Token, id, ct));
        var updated = await gmail.PatchLabel(
            access.Token,
            id,
            MailLabels.Body(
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
            new($"gmail label={id}", null),
            before.Select(pair => new FieldChange(pair.Key, pair.Value, after[pair.Key]))
        );
        return true;
    }
}
