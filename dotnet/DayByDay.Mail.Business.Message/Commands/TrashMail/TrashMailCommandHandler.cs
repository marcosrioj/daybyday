using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Recording;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.TrashMail;

// Move one message or conversation to Trash, or restore it. The provider empties Trash on its own schedule.
// DayByDay has no permission to delete mail permanently.
internal sealed class TrashMailCommandHandler(Mailboxes mailboxes, MailHistory history)
    : IRequestHandler<TrashMailCommand, bool>
{
    public async Task<bool> Handle(TrashMailCommand command, CancellationToken ct)
    {
        var request = command.Request;
        MailboxRules.Validate(request);
        var access = await mailboxes.RequireManage(ct);
        var thread = request.ThreadId != null;
        var id = request.ThreadId ?? request.MessageId!;
        var link = await history.Open(
            request.ListId,
            request.TaskId,
            request.EventId,
            thread ? $"mail thread={id}" : $"mail message={id}",
            ct
        );
        var subject = await MailLabels.Subject(
            access.Provider,
            access.Token,
            request.ThreadId,
            thread ? [] : [id],
            ct
        );

        ct.ThrowIfCancellationRequested();
        await access.Provider.Trash(access.Token, thread, id, request.Trashed, ct);
        var fields = new List<FieldChange>
        {
            new(thread ? "Email thread" : "Email message", null, id),
            new("Subject", null, subject),
            new("Trash", null, request.Trashed ? "Moved to Trash" : "Restored from Trash"),
        };
        if (link.Linked != null)
        {
            fields.Add(link.Linked);
        }
        await history.Record("mail_trash", link, fields);
        return true;
    }
}
