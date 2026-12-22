using System.Globalization;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Planning.Business.TaskItem.Abstractions;

namespace DayByDay.Mail.Business.Message.Recording;

// Link a mail action to the task or event it concerns, so that it appears in that record's history.
// The linked record is read first, which also confirms it exists before anything changes at Gmail.
internal sealed class MailHistory(ITasksService tasks, ICalendarService calendar, IChangeLog log)
{
    public sealed record Link(string Target, FieldChange? Linked);

    public async Task<Link> Open(
        string? listId,
        string? taskId,
        string? eventId,
        string fallback,
        CancellationToken ct
    )
    {
        if (taskId != null)
        {
            var task = await tasks.Get(taskId, listId!, ct);
            return new(
                $"list={task.ListId} task={task.Id}",
                new FieldChange("Linked task", null, task.Title)
            );
        }
        if (eventId != null)
        {
            var item = await calendar.Get(eventId, ct);
            return new($"primary event={item.Id}", new FieldChange("Linked event", null, item.Title));
        }
        return new(fallback, null);
    }

    // Values that look like credentials are redacted by the change log. Content of files is never recorded.
    public Task Record(string action, Link link, IEnumerable<FieldChange> fields) =>
        log.Record(action, link.Target, fields.ToArray());

    public static string? Recipients(IEnumerable<string> addresses)
    {
        var list = string.Join(", ", addresses);
        return list.Length == 0 ? null : list;
    }

    public static string? Files(IEnumerable<MailRules.Attachment> files)
    {
        var list = string.Join(
            "; ",
            files.Select(file =>
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{file.FileName} ({file.ContentType}, {file.Data.Length:N0} bytes)"
                )
            )
        );
        return list.Length == 0 ? null : list;
    }

    // Names, types and sizes of the files on a message read from Gmail.
    public static string? PartFiles(MailPart? payload)
    {
        var list = string.Join(
            "; ",
            MailProjection
                .AttachmentParts(payload)
                .Select(part =>
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{MailCompose.SafeName(part.Filename!)} ({MailProjection.ContentType(part)}, {part.Body!.Size:N0} bytes)"
                    )
                )
        );
        return list.Length == 0 ? null : list;
    }

    // The recorded view of a draft or message at Gmail, for comparison with a change.
    public static Dictionary<string, string?> Snapshot(MailItem message)
    {
        var payload = message.Payload;
        var body = MailMime.Text(payload, MailRules.MaxBody);
        return new()
        {
            ["To"] = Recipients(MailCompose.Addresses(MailMime.Find(payload, "To"))),
            ["Cc"] = Recipients(MailCompose.Addresses(MailMime.Find(payload, "Cc"))),
            ["Bcc"] = Recipients(MailCompose.Addresses(MailMime.Find(payload, "Bcc"))),
            ["Subject"] = MailCompose.Line(MailMime.Find(payload, "Subject")),
            ["Body"] = body.Length == 0 ? null : body,
            ["Attachments"] = PartFiles(payload),
        };
    }

    // The fields every outgoing message records, in the order mail_send uses.
    public static List<FieldChange> Outgoing(
        string from,
        string[] to,
        string[] cc,
        string[] bcc,
        string subject,
        string body,
        IEnumerable<MailRules.Attachment> files
    )
    {
        var fields = new List<FieldChange>
        {
            new("From", null, from),
            new("To", null, Recipients(to)),
            new("Cc", null, Recipients(cc)),
            new("Bcc", null, Recipients(bcc)),
            new("Subject", null, subject),
            new("Body", null, body.Length == 0 ? null : body),
        };
        if (Files(files) is { } names)
        {
            // Record each file's name, type and size. Attachment content never enters the activity log.
            fields.Add(new("Attachments", null, names));
        }
        return fields;
    }
}
