using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Models.Security.Constants;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed partial class McpTransportTests
{
    [Fact]
    public async Task MailSendNeedsItsOwnScopeAndRecordsTheLinkedRecord()
    {
        Configure(McpScopes.PlanningWrite, McpScopes.ActivityRead);
        var email = new
        {
            to = new[] { "recipient@example.test" },
            subject = "Sample follow-up",
            body = "Synthetic body.",
            listId = "sample",
            taskId = "task-1",
        };
        await Tool("mail_send", new { email, detail = "Owner asked to send the follow-up." }, 403);
        Assert.Equal("failed", activity.Last.Status);
        Assert.Null(mail.Sent);

        Configure(McpScopes.MailSend, McpScopes.ActivityRead);
        var tools = await Call("tools/list", new { });
        var send = Assert.Single(tools.GetProperty("tools").EnumerateArray(), tool =>
            tool.GetProperty("name").GetString() == "mail_send"
        );
        Assert.Equal(
            ["detail", "email"],
            send.GetProperty("inputSchema")
                .GetProperty("required")
                .EnumerateArray()
                .Select(item => item.GetString())
                .Order()
        );
        await Tool("mail_send", new { email }, 422);
        Assert.Equal("failed", activity.Last.Status);

        var result = await Tool("mail_send", new { email, detail = "Owner asked to send the follow-up." });
        Assert.Equal("succeeded", activity.Last.Status);
        Assert.Equal("mail_send", activity.Last.Action);
        Assert.Equal("list=sample task=task-1", activity.Last.Target);
        Assert.Equal("Email sent. Gmail message msg1.", activity.Last.Outcome);
        Assert.Equal("Owner asked to send the follow-up.", activity.Last.Detail);
        Assert.Equal(activity.Last.Id, result.GetProperty("_meta").GetProperty("interactionId").GetGuid());
        Assert.Equal(["recipient@example.test"], mail.Sent!.To);
        Assert.Equal("task-1", mail.Sent.TaskId);

        await Tool(
            "mail_send",
            new
            {
                email = new
                {
                    to = new[] { "recipient@example.test" },
                    subject = "Event note",
                    body = "",
                    eventId = "event1",
                },
                detail = "Owner asked to confirm the event.",
            }
        );
        Assert.Equal("primary event=event1", activity.Last.Target);

        mail.Failure = new ApiErrorException("gmail_send_unconfirmed", 502);
        var lost = await Tool("mail_send", new { email, detail = "Owner asked to send the follow-up." });
        Assert.True(lost.GetProperty("isError").GetBoolean());
        Assert.Equal("failed", activity.Last.Status);
        Assert.Contains("Check Sent mail", activity.Last.Outcome);
    }

    [Fact]
    public async Task OnlyMailSendWithItsScopeAcceptsAttachmentsAboveTheDefaultLimit()
    {
        var email = new
        {
            to = new[] { "recipient@example.test" },
            subject = "Sample files",
            body = "Synthetic body.",
            attachments = new object[]
            {
                new { fileName = "sample.bin", base64 = Convert.ToBase64String(new byte[200 * 1024]) },
                new { fileName = "notes.csv", text = "name,total\nSample,2\n" },
            },
        };
        const string detail = "Owner asked to send the files.";
        Configure(McpScopes.MailSend, McpScopes.PlanningWrite);
        await Tool("mail_send", new { email, detail });
        Assert.Equal(["sample.bin", "notes.csv"], mail.Sent!.Attachments!.Select(file => file.FileName));
        Assert.Equal(200 * 1024, Convert.FromBase64String(mail.Sent.Attachments![0].Base64!).Length);
        Assert.Equal("name,total\nSample,2\n", mail.Sent.Attachments[1].Text);

        // The raised bound belongs to mail_send. Other tools keep the default even with this key.
        await Tool("task_create", new { task = new { title = new string('x', 70_000) }, detail }, 400);
        Configure(McpScopes.PlanningWrite, McpScopes.KnowledgeWrite);
        await Tool("mail_send", new { email, detail }, 400);

        // An attachment the rules reject is explained to the client and logged as failed.
        Configure(McpScopes.MailSend);
        mail.Failure = new ApiErrorException("blocked_mail_attachment");
        var blocked = await Tool("mail_send", new { email, detail });
        Assert.True(blocked.GetProperty("isError").GetBoolean());
        Assert.Equal("failed", activity.Last.Status);
        Assert.Contains("Gmail blocks this file type", activity.Last.Outcome);
    }

    private sealed class Mail : IMailService
    {
        public MailSendRequestDto? Sent { get; private set; }
        public ApiErrorException? Failure { get; set; }

        public Task<string> SendMessage(MailSendRequestDto request, CancellationToken ct)
        {
            if (Failure != null)
            {
                throw Failure;
            }
            Sent = request;
            return Task.FromResult("msg1");
        }

        public Task<MailStatusDto> Status(CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> Configure(MailSettingsRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> Watch(CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> StopWatch(CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> Receive(MailPushRequestDto request, string? authorization, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
