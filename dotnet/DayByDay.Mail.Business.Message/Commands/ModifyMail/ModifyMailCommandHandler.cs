using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ModifyMail;

// Mark read or unread, star, archive or return to the inbox, mark important, and add or remove labels,
// in one call to the provider. The log names the messages or conversation and each requested change.
internal sealed class ModifyMailCommandHandler(Mailboxes mailboxes, MailHistory history)
    : IRequestHandler<ModifyMailCommand, bool>
{
    public async Task<bool> Handle(ModifyMailCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var change = MailboxRules.Validate(request);
        var access = await mailboxes.RequireManage(ct);
        var fallback =
            change.Thread != null ? $"mail thread={change.Thread}"
            : change.Messages.Length == 1 ? $"mail message={change.Messages[0]}"
            : "mail";
        var link = await history.Open(request.ListId, request.TaskId, request.EventId, fallback, ct);
        var subject = await MailLabels.Subject(
            access.Provider,
            access.Token,
            change.Thread,
            change.Messages,
            ct
        );
        var names = await MailLabels.Names(
            access.Provider,
            access.Token,
            [.. request.AddLabelIds ?? [], .. request.RemoveLabelIds ?? []],
            ct
        );

        ct.ThrowIfCancellationRequested();
        if (change.Thread != null)
        {
            await access.Provider.ModifyThread(access.Token, change.Thread, change.Add, change.Remove, ct);
        }
        else
        {
            await access.Provider.Modify(access.Token, change.Messages, change.Add, change.Remove, ct);
        }

        static string? YesNo(bool? value) =>
            value switch
            {
                true => "Yes",
                false => "No",
                null => null,
            };
        string? Named(string[]? ids) =>
            ids is { Length: > 0 }
                ? string.Join(", ", ids.Select(id => names.GetValueOrDefault(id, id)))
                : null;
        var fields = new List<FieldChange>
        {
            change.Thread != null
                ? new("Email thread", null, change.Thread)
                : new(
                    change.Messages.Length == 1 ? "Email message" : "Email messages",
                    null,
                    string.Join(", ", change.Messages)
                ),
            new("Subject", null, subject),
            new("Read", null, YesNo(request.Read)),
            new("Starred", null, YesNo(request.Starred)),
            new("Archived", null, YesNo(request.Archived)),
            new("Important", null, YesNo(request.Important)),
            new("Added labels", null, Named(request.AddLabelIds)),
            new("Removed labels", null, Named(request.RemoveLabelIds)),
        };
        if (link.Linked != null)
        {
            fields.Add(link.Linked);
        }
        await history.Record("mail_modify", link, fields);
        return true;
    }
}
