using System.ComponentModel;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Mail.Dtos.Mail;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

internal sealed class MailTools
{
    [McpServerTool(Name = "mail_send", ReadOnly = false, Destructive = false, OpenWorld = true)]
    [Description(
        "Send one plain-text email from the owner's Gmail account. Use only when the owner asked for this message. "
            + "Link it to a task with listId and taskId from tasks_list, or to an event with eventId from events_list. "
            + "The activity log records recipients, subject, body and the Gmail IDs against that record. "
            + "If the result is uncertain, check Gmail Sent mail before sending again."
    )]
    public static async Task<string> Send(
        IMailService service,
        McpInvocation call,
        [Description(
            "to: 1–50 bare addresses in total with optional cc and bcc. subject: 1–250 characters. "
                + "body: plain text up to 16,000 characters. Optional listId with taskId, or eventId."
        )]
            MailSendRequestDto email,
        [Description(McpInvocation.DetailHint)] string detail,
        CancellationToken ct
    ) => call.SentMail(await service.SendMessage(email, ct));
}
