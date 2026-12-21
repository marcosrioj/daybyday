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
        await Tool(
            "task_delete",
            new
            {
                id = "t",
                listId = "l",
                etag = new string('x', 70_000),
                detail,
            },
            400
        );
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

    private static readonly string[] MailReadTools =
    [
        "mail_search",
        "mail_get",
        "mail_thread_get",
        "mail_attachment_get",
        "mail_labels_list",
        "mail_drafts_list",
        "mail_draft_get",
    ];

    private static readonly string[] MailWriteTools =
    [
        "mail_draft_create",
        "mail_draft_update",
        "mail_draft_delete",
        "mail_label_create",
        "mail_label_update",
        "mail_label_delete",
        "mail_modify",
        "mail_trash",
    ];

    private async Task<string[]> ToolNames() =>
        (await Call("tools/list", new { }))
            .GetProperty("tools")
            .EnumerateArray()
            .Select(tool => tool.GetProperty("name").GetString()!)
            .Where(name => name.StartsWith("mail_", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();

    [Fact]
    public async Task EachMailPermissionListsOnlyItsOwnTools()
    {
        Configure(McpScopes.MailRead);
        Assert.Equal(MailReadTools.Order(StringComparer.Ordinal), await ToolNames());
        Configure(McpScopes.MailWrite);
        Assert.Equal(MailWriteTools.Order(StringComparer.Ordinal), await ToolNames());
        Configure(McpScopes.MailSend);
        Assert.Equal(["mail_draft_send", "mail_forward", "mail_reply", "mail_send"], await ToolNames());
        Configure(McpScopes.PlanningWrite, McpScopes.KnowledgeRead);
        Assert.Empty(await ToolNames());
    }

    [Fact]
    public async Task ReadingMailNeedsTheReadScopeAndLogsWhichEmailWasRead()
    {
        Configure(McpScopes.MailSend, McpScopes.MailWrite);
        await Tool("mail_search", new { query = "is:unread" }, 403);
        Assert.Empty(mail.Calls);

        Configure(McpScopes.MailRead);
        var page = await Tool(
            "mail_search",
            new
            {
                query = "is:unread",
                labelIds = new[] { "INBOX" },
                limit = 5,
            }
        );
        Assert.False(page.TryGetProperty("isError", out var failed) && failed.GetBoolean());
        var search = Assert.IsType<MailSearchRequestDto>(mail.Calls[^1]);
        Assert.Equal(("is:unread", 5), (search.Query, search.Limit));
        Assert.Equal(
            ("mail_search", "gmail", "succeeded"),
            (activity.Last.Action, activity.Last.Target, activity.Last.Status)
        );

        async Task Read(string tool, object arguments, string target)
        {
            await Tool(tool, arguments);
            Assert.Equal(
                (tool, target, "succeeded"),
                (activity.Last.Action, activity.Last.Target, activity.Last.Status)
            );
        }
        await Read("mail_get", new { messageId = "msg1" }, "gmail message=msg1");
        await Read("mail_thread_get", new { threadId = "thread1" }, "gmail thread=thread1");
        await Read("mail_attachment_get", new { messageId = "msg1", partId = "1" }, "gmail message=msg1");
        await Read("mail_labels_list", new { }, "gmail");
        await Read("mail_drafts_list", new { query = "subject:plan" }, "gmail");
        await Read("mail_draft_get", new { draftId = "r-1" }, "gmail draft=r-1");
        Assert.Equal(("msg1", "1"), Assert.IsType<(string, string)>(mail.Calls[3]));

        // Message IDs can come from email content. One that is not a plain ID never reaches the target.
        await Tool("mail_get", new { messageId = "msg1 extra=1" });
        Assert.Equal("gmail", activity.Last.Target);
        await Tool("mail_get", new { messageId = "msg1", other = true }, 422);
        Assert.Equal("invalid_arguments", activity.Last.Outcome);
    }

    [Fact]
    public async Task ManagingMailNeedsTheWriteScopeAndADetail()
    {
        const string detail = "Owner asked to tidy the inbox.";
        var change = new
        {
            messageIds = new[] { "msg1" },
            read = true,
            archived = true,
        };
        Configure(McpScopes.MailRead, McpScopes.MailSend);
        await Tool("mail_modify", new { change, detail }, 403);

        Configure(McpScopes.MailWrite);
        await Tool("mail_modify", new { change }, 422);
        Assert.Equal("invalid_detail", activity.Last.Outcome);
        await Tool("mail_modify", new { change, detail });
        Assert.Equal(
            ("mail_modify", "gmail message=msg1", "succeeded"),
            (activity.Last.Action, activity.Last.Target, activity.Last.Status)
        );
        Assert.Equal(true, Assert.IsType<MailModifyRequestDto>(mail.Calls[^1]).Archived);

        await Tool(
            "mail_modify",
            new
            {
                change = new
                {
                    threadId = "thread1",
                    starred = true,
                    listId = "sample",
                    taskId = "task-1",
                },
                detail,
            }
        );
        Assert.Equal("list=sample task=task-1", activity.Last.Target);
        await Tool("mail_trash", new { trash = new { trashed = true, threadId = "thread1" }, detail });
        Assert.Equal("gmail thread=thread1", activity.Last.Target);

        await Tool(
            "mail_draft_create",
            new
            {
                draft = new
                {
                    body = "Draft text.",
                    subject = "Plan",
                    to = new[] { "a@example.test" },
                },
                detail,
            }
        );
        Assert.Equal(
            ("gmail draft=r-7", "Gmail draft r-7 saved."),
            (activity.Last.Target, activity.Last.Outcome)
        );
        await Tool(
            "mail_draft_create",
            new { draft = new { body = "Draft text.", eventId = "event1" }, detail }
        );
        Assert.Equal("primary event=event1", activity.Last.Target);
        await Tool(
            "mail_draft_update",
            new
            {
                draftId = "r-7",
                draft = new { body = "Edited." },
                detail,
            }
        );
        Assert.Equal("gmail draft=r-7", activity.Last.Target);
        await Tool("mail_draft_delete", new { draftId = "r-7", detail });
        Assert.Equal("gmail draft=r-7", activity.Last.Target);

        await Tool("mail_label_create", new { label = new { name = "Projects" }, detail });
        Assert.Equal(
            ("gmail label=Label_8", "Gmail label created."),
            (activity.Last.Target, activity.Last.Outcome)
        );
        await Tool(
            "mail_label_update",
            new
            {
                labelId = "Label_8",
                label = new { name = "Archive" },
                detail,
            }
        );
        Assert.Equal("gmail label=Label_8", activity.Last.Target);
        await Tool("mail_label_delete", new { labelId = "Label_8", detail });
        Assert.Equal("gmail label=Label_8", activity.Last.Target);

        // Sending a draft is sending mail. It needs mail:send, not mail:write.
        await Tool("mail_draft_send", new { draftId = "r-7", detail }, 403);
        mail.Failure = new ApiErrorException("gmail_modify_denied");
        var denied = await Tool(
            "mail_trash",
            new { trash = new { trashed = true, messageId = "msg1" }, detail }
        );
        Assert.True(denied.GetProperty("isError").GetBoolean());
        Assert.Contains("Gmail", activity.Last.Outcome);
        Assert.Equal("failed", activity.Last.Status);
    }

    [Fact]
    public async Task RepliesForwardsAndDraftsAreSentOnlyWithTheSendScope()
    {
        const string detail = "Owner asked to answer the sender.";
        var file = new { fileName = "sample.bin", base64 = Convert.ToBase64String(new byte[200 * 1024]) };
        Configure(McpScopes.MailWrite, McpScopes.MailRead);
        await Tool("mail_reply", new { reply = new { messageId = "msg1", body = "Thanks." }, detail }, 403);
        await Tool(
            "mail_forward",
            new { forward = new { messageId = "msg1", to = new[] { "b@example.test" } }, detail },
            403
        );

        Configure(McpScopes.MailSend);
        await Tool(
            "mail_reply",
            new
            {
                reply = new
                {
                    messageId = "msg1",
                    body = "Thanks.",
                    attachments = new[] { file },
                },
                detail,
            }
        );
        Assert.Equal(("mail_reply", "gmail message=msg1"), (activity.Last.Action, activity.Last.Target));
        Assert.Equal("Reply sent. Gmail message msg4.", activity.Last.Outcome);
        Assert.Single(Assert.IsType<MailReplyRequestDto>(mail.Calls[^1]).Attachments!);

        await Tool(
            "mail_forward",
            new
            {
                forward = new
                {
                    messageId = "msg1",
                    to = new[] { "b@example.test" },
                    listId = "sample",
                    taskId = "task-1",
                },
                detail,
            }
        );
        Assert.Equal(
            ("list=sample task=task-1", "Message forwarded. Gmail message msg5."),
            (activity.Last.Target, activity.Last.Outcome)
        );
        await Tool("mail_draft_send", new { draftId = "r-7", detail });
        Assert.Equal(
            ("mail_draft_send", "gmail draft=r-7", "succeeded"),
            (activity.Last.Action, activity.Last.Target, activity.Last.Status)
        );
        await Tool("mail_reply", new { reply = new { messageId = "msg1", body = "Thanks." } }, 422);

        // The upload bound covers the tools that carry files, and only with a scope that allows them.
        Configure(McpScopes.MailWrite);
        await Tool(
            "mail_draft_create",
            new { draft = new { body = "Files.", attachments = new[] { file } }, detail }
        );
        Assert.Equal("succeeded", activity.Last.Status);
        await Tool(
            "mail_modify",
            new
            {
                change = new { messageIds = new[] { "msg1" }, read = true },
                detail = new string('x', 70_000),
            },
            400
        );
        Configure(McpScopes.MailRead);
        await Tool("mail_search", new { query = new string('x', 70_000) }, 400);
    }

    private sealed class Mail : IMailService
    {
        public MailSendRequestDto? Sent { get; private set; }
        public int Sends { get; private set; }
        public ApiErrorException? Failure { get; set; }

        public Task<string> SendMessage(MailSendRequestDto request, CancellationToken ct)
        {
            Sends++;
            if (Failure != null)
            {
                throw Failure;
            }
            Sent = request;
            return Task.FromResult("msg1");
        }

        public Task<MailStatusDto> Status(CancellationToken ct) => throw new NotSupportedException();

        public Task<MailNotificationDto[]> Notifications(CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> MarkNotificationsRead(
            MailNotificationsReadRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<bool> Configure(MailSettingsRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> Watch(CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> StopWatch(CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> Receive(MailPushRequestDto request, string? authorization, CancellationToken ct) =>
            throw new NotSupportedException();

        public List<object> Calls { get; } = [];

        private Task<T> Record<T>(object request, T result)
        {
            if (Failure != null)
            {
                throw Failure;
            }
            Calls.Add(request);
            return Task.FromResult(result);
        }

        private static MailSummaryDto Summary(string id) =>
            new(
                id,
                "thread1",
                ["INBOX"],
                "Sender <sender@example.test>",
                null,
                "Sample",
                null,
                "",
                true,
                false
            );

        private static MailMessageDto Full(string id) =>
            new(
                id,
                "thread1",
                ["INBOX"],
                "Sender <sender@example.test>",
                "owner@example.test",
                null,
                null,
                null,
                "Sample",
                null,
                "",
                false,
                false,
                "Synthetic body.",
                []
            );

        public Task<MailSearchPageDto> Search(MailSearchRequestDto request, CancellationToken ct) =>
            Record(request, new MailSearchPageDto([Summary("msg1"), Summary("msg2")], "next", 2));

        public Task<MailMessageDto> GetMessage(string id, CancellationToken ct) => Record(id, Full(id));

        public Task<MailThreadDto> GetThread(string id, CancellationToken ct) =>
            Record(id, new MailThreadDto(id, 1, [Full("msg1")], []));

        public Task<MailAttachmentContentDto> GetAttachment(
            string messageId,
            string partId,
            CancellationToken ct
        ) =>
            Record(
                (messageId, partId),
                new MailAttachmentContentDto(messageId, partId, "notes.txt", "text/plain", 4, "text", null)
            );

        public Task<MailLabelDto[]> Labels(CancellationToken ct) =>
            Record("labels", new MailLabelDto[] { new("INBOX", "INBOX", "system", null, null, null, null) });

        public Task<MailDraftPageDto> Drafts(MailDraftSearchRequestDto request, CancellationToken ct) =>
            Record(request, new MailDraftPageDto([new("r-1", Summary("msg3"))], null, 1));

        public Task<MailDraftDto> GetDraft(string id, CancellationToken ct) =>
            Record(id, new MailDraftDto(id, Full("msg3")));

        public Task<string> Reply(MailReplyRequestDto request, CancellationToken ct) =>
            Record(request, "msg4");

        public Task<string> Forward(MailForwardRequestDto request, CancellationToken ct) =>
            Record(request, "msg5");

        public Task<string> SendDraft(MailDraftActionRequestDto request, CancellationToken ct) =>
            Record(request, "msg6");

        public Task<string> CreateDraft(MailDraftCreateRequestDto request, CancellationToken ct) =>
            Record(request, "r-7");

        public Task<bool> UpdateDraft(string id, MailDraftUpdateRequestDto request, CancellationToken ct) =>
            Record((id, request), true);

        public Task<bool> DeleteDraft(MailDraftActionRequestDto request, CancellationToken ct) =>
            Record(request, true);

        public Task<string> CreateLabel(MailLabelCreateRequestDto request, CancellationToken ct) =>
            Record(request, "Label_8");

        public Task<bool> UpdateLabel(string id, MailLabelUpdateRequestDto request, CancellationToken ct) =>
            Record((id, request), true);

        public Task<bool> DeleteLabel(string id, CancellationToken ct) => Record(id, true);

        public Task<bool> Modify(MailModifyRequestDto request, CancellationToken ct) => Record(request, true);

        public Task<bool> Trash(MailTrashRequestDto request, CancellationToken ct) => Record(request, true);
    }
}
