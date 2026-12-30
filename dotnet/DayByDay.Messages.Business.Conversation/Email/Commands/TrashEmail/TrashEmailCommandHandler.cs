using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.TrashEmail;

// Move one message or conversation to Trash, or restore it. The provider empties Trash on its own schedule.
// DayByDay has no permission to delete mail permanently.
internal sealed class TrashEmailCommandHandler(
    MessageRights rights,
    Mailboxes mailboxes,
    EmailMarks marks,
    EmailHistory history
) : IRequestHandler<TrashEmailCommand, bool>
{
    public async Task<bool> Handle(TrashEmailCommand command, CancellationToken ct)
    {
        rights.Require(MessageChannels.Email, MessageRights.Send);
        var request = command.Request;
        MailboxRules.Validate(request);
        var session = await mailboxes.RequireManage<IEmailOrganizer>(request.AccountId, ct);
        var organizer = session.Use<IEmailOrganizer>();
        var thread = request.RemoteThreadId != null;
        var id = request.RemoteThreadId ?? request.RemoteId!;
        var subject = await EmailLabels.Subject(session, request.RemoteThreadId, thread ? [] : [id], ct);

        ct.ThrowIfCancellationRequested();
        await organizer.Trash(session.Token, thread, id, request.Trashed, ct);
        string[] trash = [EmailRows.Trash];
        await marks.Apply(
            session.Id,
            request.RemoteThreadId,
            thread ? [] : [id],
            request.Trashed ? trash : [],
            request.Trashed ? [] : trash
        );
        await history.Record(
            "messages_trash",
            thread ? $"{EmailHistory.Target} thread={id}" : $"{EmailHistory.Target} message={id}",
            [
                new(thread ? "Email thread" : "Email message", null, id),
                new("Subject", null, subject),
                new("Trash", null, request.Trashed ? "Moved to Trash" : "Restored from Trash"),
            ]
        );
        return true;
    }
}
