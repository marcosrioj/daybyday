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
