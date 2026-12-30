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

namespace DayByDay.Messages.Business.Conversation.Email.Commands.DeleteEmailLabel;

// The messages of a deleted label stay in the mailbox without it.
internal sealed class DeleteEmailLabelCommandHandler(
    MessageRights rights,
    Mailboxes mailboxes,
    EmailHistory history
) : IRequestHandler<DeleteEmailLabelCommand, bool>
{
    public async Task<bool> Handle(DeleteEmailLabelCommand command, CancellationToken ct)
    {
        rights.Require(MessageChannels.Email, MessageRights.Write);
        var session = await mailboxes.RequireManage<IEmailLabels>(command.AccountId, ct);
        var labels = session.Use<IEmailLabels>();
        var id = MailboxRules.UserLabelId(labels, command.Id);
        var before = EmailLabels.Fields(await labels.GetLabel(session.Token, id, ct));
        await labels.DeleteLabel(session.Token, id, ct);
        await history.Record(
            "messages_label_delete",
            $"{EmailHistory.Target} label={id}",
            before.Select(pair => new FieldChange(pair.Key, pair.Value, null))
        );
        return true;
    }
}
