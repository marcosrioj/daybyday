using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.CreateMailLabel;

internal sealed class CreateMailLabelCommandHandler(Mailboxes mailboxes, MailHistory history)
    : IRequestHandler<CreateMailLabelCommand, string>
{
    public async Task<string> Handle(CreateMailLabelCommand command, CancellationToken ct)
    {
        var request = command.Request;
        MailboxRules.Validate(request);
        var access = await mailboxes.RequireManage(ct);
        var created = await access.Provider.CreateLabel(
            access.Token,
            MailLabels.Edit(
                request.Name,
                request.LabelListVisibility,
                request.MessageListVisibility,
                request.BackgroundColor,
                request.TextColor
            ),
            ct
        );
        var fields = MailLabels
            .Fields(created)
            .Select(pair => new FieldChange(pair.Key, null, pair.Value))
            .Append(new("Email label", null, created.Id));
        await history.Record("mail_label_create", new($"mail label={created.Id}", null), fields);
        return created.Id;
    }
}
