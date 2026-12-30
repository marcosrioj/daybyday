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

namespace DayByDay.Messages.Business.Conversation.Email.Commands.ModifyEmail;

// Mark read or unread, star, archive or return to the inbox, mark important or spam, and add or remove labels, in one call to
// the provider. The log names the messages or conversation and each requested change.
internal sealed class ModifyEmailCommandHandler(
    MessageRights rights,
    Mailboxes mailboxes,
    EmailMarks marks,
    EmailHistory history
) : IRequestHandler<ModifyEmailCommand, bool>
{
    public async Task<bool> Handle(ModifyEmailCommand command, CancellationToken ct)
    {
        rights.Require(MessageChannels.Email, MessageRights.Write);
        var request = command.Request;
        var change = MailboxRules.Validate(request);
        var session = await mailboxes.RequireManage<IEmailOrganizer>(request.AccountId, ct);
        var organizer = session.Use<IEmailOrganizer>();
        var subject = await EmailLabels.Subject(session, change.Thread, change.Messages, ct);
        var names = await EmailLabels.Names(
            session,
            [.. request.AddLabelIds ?? [], .. request.RemoveLabelIds ?? []],
            ct
        );

        ct.ThrowIfCancellationRequested();
        if (change.Thread != null)
        {
            await organizer.ModifyThread(session.Token, change.Thread, change.Add, change.Remove, ct);
        }
        else
        {
            await organizer.Modify(session.Token, change.Messages, change.Add, change.Remove, ct);
        }
        await marks.Apply(session.Id, change.Thread, change.Messages, change.Add, change.Remove);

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
        await history.Record(
            "messages_modify",
            change.Thread != null ? $"{EmailHistory.Target} thread={change.Thread}"
                : change.Messages.Length == 1 ? $"{EmailHistory.Target} message={change.Messages[0]}"
                : EmailHistory.Target,
            [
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
                new("Spam", null, YesNo(request.Spam)),
                new("Added labels", null, Named(request.AddLabelIds)),
                new("Removed labels", null, Named(request.RemoveLabelIds)),
            ]
        );
        return true;
    }
}
