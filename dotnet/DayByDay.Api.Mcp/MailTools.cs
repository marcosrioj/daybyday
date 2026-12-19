using System.ComponentModel;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Mail.Dtos.Mail;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

internal sealed class MailTools
{
    [McpServerTool(Name = "mail_send", ReadOnly = false, Destructive = false, OpenWorld = true)]
    [Description(
        "Send one plain-text email from the owner's Gmail account, with optional attachments. "
            + "Use only when the owner asked for this message. "
            + "Link it to a task with listId and taskId from tasks_list, or to an event with eventId from events_list. "
            + "The activity log records recipients, subject, body, attachment names, types and sizes, and the Gmail IDs "
            + "against that record. Attachment content is never logged. "
            + "If the result is uncertain, check Gmail Sent mail before sending again."
    )]
    public static async Task<string> Send(
        IMailService service,
        McpInvocation call,
        [Description(
            "to: 1–50 bare addresses in total with optional cc and bcc. subject: 1–250 characters. "
                + "body: plain text up to 16,000 characters. Optional listId with taskId, or eventId. "
                + "attachments: up to 10 files and 10 MB in total. Each has fileName, optional contentType "
                + "(inferred from the extension), and exactly one of text (UTF-8 file content such as CSV or ICS) "
                + "or base64 (standard base64 of any other file). Gmail blocks executable types such as .exe."
        )]
            MailSendRequestDto email,
        [Description(McpInvocation.DetailHint)] string detail,
        CancellationToken ct
    ) => call.SentMail(await service.SendMessage(email, ct));
}
