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

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CreateEmailLabel;

internal sealed class CreateEmailLabelCommandHandler(
    MessageRights rights,
    Mailboxes mailboxes,
    EmailHistory history
) : IRequestHandler<CreateEmailLabelCommand, string>
{
    public async Task<string> Handle(CreateEmailLabelCommand command, CancellationToken ct)
    {
        rights.Require(MessageChannels.Email, MessageRights.Write);
        var request = command.Request;
        MailboxRules.Validate(request);
        var session = await mailboxes.RequireManage<IEmailLabels>(request.AccountId, ct);
        var label = await session
            .Use<IEmailLabels>()
            .CreateLabel(
                session.Token,
                EmailLabels.Edit(
                    request.Name,
                    request.LabelListVisibility,
                    request.MessageListVisibility,
                    request.BackgroundColor,
                    request.TextColor
                ),
                ct
            );
        await history.Record(
            "messages_label_create",
            $"{EmailHistory.Target} label={label.Id}",
            EmailLabels.Fields(label).Select(pair => new FieldChange(pair.Key, null, pair.Value))
        );
        return label.Id;
    }
}
