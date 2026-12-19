using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.SendMail;

// Send once from the owner's Gmail account. A linked record is read first so its history is exact.
internal sealed class SendMailCommandHandler(
    GoogleMail gmail,
    IGoogleMailCredentials credentials,
    IGoogleTasksService tasks,
    ICalendarService calendar,
    IChangeLog log
) : IRequestHandler<SendMailCommand, string>
{
    public async Task<string> Handle(SendMailCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var message = MailRules.Validate(request);
        var access = await credentials.GetAccess(ct) ?? throw new ApiErrorException("gmail_disconnected");

        string target;
        FieldChange? linked = null;
        if (request.TaskId is { } taskId)
        {
            var task = await tasks.Get(taskId, request.ListId!, ct);
            target = $"list={request.ListId} task={taskId}";
            linked = new FieldChange("Linked task", null, task.Title);
        }
        else if (request.EventId is { } eventId)
        {
            var item = await calendar.Get(eventId, ct);
            target = $"primary event={eventId}";
            linked = new FieldChange("Linked event", null, item.Title);
        }
        else
        {
            target = "gmail";
        }

        ct.ThrowIfCancellationRequested();
        var raw = MailMime.Build(
            access.Email,
            message.To,
            message.Cc,
            message.Bcc,
            message.Subject,
            message.Body
        );
        var sent = await gmail.Send(access.Token, raw, ct);
        var fields = new List<FieldChange>
        {
            new("From", null, access.Email),
            new("To", null, string.Join(", ", message.To)),
            new("Cc", null, message.Cc.Length == 0 ? null : string.Join(", ", message.Cc)),
            new("Bcc", null, message.Bcc.Length == 0 ? null : string.Join(", ", message.Bcc)),
            new("Subject", null, message.Subject),
            new("Body", null, message.Body.Length == 0 ? null : message.Body),
        };
        if (linked != null)
        {
            fields.Add(linked);
        }
        fields.Add(new("Gmail message", null, sent.Id));
        fields.Add(new("Gmail thread", null, sent.ThreadId));
        await log.Record("mail_send", target, fields.ToArray());
        return sent.Id;
    }
}
