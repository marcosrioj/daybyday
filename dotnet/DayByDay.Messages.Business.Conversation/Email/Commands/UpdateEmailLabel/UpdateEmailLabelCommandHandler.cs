using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.UpdateEmailLabel;

// Change only the supplied fields of one of the user's labels and log the difference.
internal sealed class UpdateEmailLabelCommandHandler(
    MessageRights rights,
    Mailboxes mailboxes,
    EmailHistory history
) : IRequestHandler<UpdateEmailLabelCommand, bool>
{
    public async Task<bool> Handle(UpdateEmailLabelCommand command, CancellationToken ct)
    {
        rights.Require(MessageChannels.Email, MessageRights.Write);
        var request = command.Request;
        MailboxRules.Validate(request);
        var session = await mailboxes.RequireManage<IEmailLabels>(request.AccountId, ct);
        var labels = session.Use<IEmailLabels>();
        var id = MailboxRules.UserLabelId(labels, command.Id);
        var before = EmailLabels.Fields(await labels.GetLabel(session.Token, id, ct));
        var updated = await labels.PatchLabel(
            session.Token,
            id,
            EmailLabels.Edit(
                request.Name,
                request.LabelListVisibility,
                request.MessageListVisibility,
                request.BackgroundColor,
                request.TextColor
            ),
            ct
        );
        var after = EmailLabels.Fields(updated);
        await history.Record(
            "messages_label_update",
            $"{EmailHistory.Target} label={id}",
            before.Select(pair => new FieldChange(pair.Key, pair.Value, after[pair.Key]))
        );
        return true;
    }
}
