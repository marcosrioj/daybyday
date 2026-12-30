using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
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
            itemKind = "task",
            itemId = "task-1",
        };
        await Tool(
            "messages_send",
            new
            {
                email,
                idempotencyKey = Guid.NewGuid().ToString(),
                detail = "The user asked to send the follow-up.",
            },
            403
        );
        Assert.Equal("failed", activity.Last.Status);
        Assert.Null(messages.Sent);

        Configure(McpScopes.EmailSend, McpScopes.ActivityRead);
        var tools = await Call("tools/list", new { });
        var send = Assert.Single(tools.GetProperty("tools").EnumerateArray(), tool =>
            tool.GetProperty("name").GetString() == "messages_send"
        );
        Assert.Equal(
            ["detail", "idempotencyKey"],
            send.GetProperty("inputSchema")
                .GetProperty("required")
                .EnumerateArray()
                .Select(item => item.GetString())
                .Order()
        );
        await Refused("messages_send", new { email }, "detail");
        Assert.Null(messages.Sent);

        var result = await Tool(
            "messages_send",
            new
            {
                email,
                idempotencyKey = Guid.NewGuid().ToString(),
                detail = "The user asked to send the follow-up.",
            }
        );
        Assert.Equal("succeeded", activity.Last.Status);
        Assert.Equal("messages_send", activity.Last.Action);
        Assert.Equal("task=task-1", activity.Last.Target);
        Assert.Equal($"Message {MessageService.MessageId:D} is sent.", activity.Last.Outcome);
        Assert.Equal("The user asked to send the follow-up.", activity.Last.Detail);
        Assert.Equal(activity.Last.Id, result.GetProperty("_meta").GetProperty("interactionId").GetGuid());
        Assert.Equal(["recipient@example.test"], messages.Sent!.To);
        Assert.Equal("task-1", messages.Sent.ItemId);

        await Tool(
            "messages_send",
            new
            {
                email = new
                {
                    to = new[] { "recipient@example.test" },
                    subject = "Event note",
                    body = "",
                    itemKind = "event",
                    itemId = "event1",
                },
                detail = "The user asked to confirm the event.",
            }
        );
        Assert.Equal("primary event=event1", activity.Last.Target);

        messages.Failure = new ApiErrorException("email_send_unconfirmed", 502);
        var lost = await Tool(
            "messages_send",
            new
            {
                email,
                idempotencyKey = Guid.NewGuid().ToString(),
                detail = "The user asked to send the follow-up.",
            }
        );
        Assert.True(lost.GetProperty("isError").GetBoolean());
        Assert.Equal("failed", activity.Last.Status);
        Assert.Contains("Check the sent mail", activity.Last.Outcome);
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
        const string detail = "The user asked to send the files.";
        Configure(McpScopes.EmailSend, McpScopes.PlanningWrite);
        await Tool(
            "messages_send",
            new
            {
                email,
                idempotencyKey = Guid.NewGuid().ToString(),
                detail,
            }
        );
        Assert.Equal(["sample.bin", "notes.csv"], messages.Sent!.Attachments!.Select(file => file.FileName));
        Assert.Equal(200 * 1024, Convert.FromBase64String(messages.Sent.Attachments![0].Base64!).Length);
        Assert.Equal("name,total\nSample,2\n", messages.Sent.Attachments[1].Text);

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
        Configure(McpScopes.PlanningWrite, McpScopes.MemoryWrite);
        await Tool(
            "messages_send",
            new
            {
                email,
                idempotencyKey = Guid.NewGuid().ToString(),
                detail,
            },
            400
        );

        // An attachment the rules reject is explained to the client and logged as failed.
        Configure(McpScopes.EmailSend);
        messages.Failure = new ApiErrorException("blocked_email_attachment");
        var blocked = await Tool(
            "messages_send",
            new
            {
                email,
                idempotencyKey = Guid.NewGuid().ToString(),
                detail,
            }
        );
        Assert.True(blocked.GetProperty("isError").GetBoolean());
        Assert.Equal("failed", activity.Last.Status);
        Assert.Contains("blocks this file type", activity.Last.Outcome);
    }

    [Fact]
    public async Task ASavedFileNeedsThePermissionToReadIt()
    {
        const string detail = "The user asked to send the saved file.";
        object Email(object file) =>
            new
            {
                to = new[] { "recipient@example.test" },
                subject = "Sample files",
                body = "Synthetic body.",
                attachments = new[] { file },
            };
        var saved = Email(new { attachmentId = "8f7f7a52-5f0f-4a53-9d0a-0f3f3a1b2c4d" });

        Configure(McpScopes.EmailSend);
        messages.Failure = ApiErrorException.MissingScope(McpScopes.PlanningRead);
        var refused = await Tool(
            "messages_send",
            new
            {
                email = saved,
                idempotencyKey = Guid.NewGuid().ToString(),
                detail,
            }
        );
        Assert.True(refused.GetProperty("isError").GetBoolean());
        Assert.Equal("failed", activity.Last.Status);
        Assert.Contains(McpScopes.PlanningRead, refused.GetRawText());
        Assert.Null(messages.Sent);

        // The files of tasks and events are readable now. Those of a question still name the scope that is missing.
        messages.Failure = null;
        Configure(McpScopes.EmailSend, McpScopes.PlanningRead);
        await Tool(
            "messages_send",
            new
            {
                email = saved,
                idempotencyKey = Guid.NewGuid().ToString(),
                detail,
            }
        );
        Assert.Equal("8f7f7a52-5f0f-4a53-9d0a-0f3f3a1b2c4d", messages.Sent!.Attachments![0].AttachmentId);
        Assert.Null(messages.Sent.Attachments[0].FileName);
        messages.Failure = ApiErrorException.MissingScope(McpScopes.MemoryRead);
        var question = await Failed(
            "messages_send",
            new
            {
                email = saved,
                detail,
                idempotencyKey = "question",
            }
        );
        Assert.Equal(
            McpScopes.MemoryRead,
            question.Body.GetProperty("details").GetProperty("requiredScope").GetString()
        );

        messages.Failure = null;
        Configure(McpScopes.EmailSend, McpScopes.PlanningRead, McpScopes.MemoryRead);
        await Tool(
            "messages_send",
            new
            {
                email = saved,
                idempotencyKey = Guid.NewGuid().ToString(),
                detail,
            }
        );
        Assert.Equal("succeeded", activity.Last.Status);

        // A file of a message needs nothing more, as when a message is forwarded with its files.
        Configure(McpScopes.EmailSend);
        await Tool(
            "messages_send",
            new
            {
                email = Email(new { remoteId = "msg1", partId = "1" }),
                idempotencyKey = "part",
                detail,
            }
        );
        Assert.Equal(
            ("msg1", "1"),
            (messages.Sent.Attachments![0].RemoteId, messages.Sent.Attachments[0].PartId)
        );
    }

    [Fact]
    public async Task MessageKeysNeverCrossChannelsOrPermissions()
    {
        var args = new
        {
            draftId = MessageService.MessageId,
            approval = MessageService.Approval,
            detail = Why,
            idempotencyKey = "one-route",
        };
        Configure(McpScopes.SmsSend, McpScopes.SmsRead);
        await Tool("messages_send", args);
        Configure(McpScopes.EmailSend);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", (await Failed("messages_send", args)).Code);
        Configure(McpScopes.SmsSend);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", (await Failed("messages_send", args)).Code);
        Assert.Single(messages.Calls);
        await records.Reserve("old", "sms_send", "old-hash", default);
        await records.Complete("old", "old-result", default);
        Assert.Equal(
            "IDEMPOTENCY_KEY_REUSED",
            (await Failed("messages_send", args with { idempotencyKey = "old" })).Code
        );
        Assert.Single(messages.Calls);
    }

    [Fact]
    public async Task AConflictingDraftMustReachValidationWithTheEmail()
    {
        Configure(McpScopes.EmailSend);
        var email = new
        {
            to = new[] { "sample@example.test" },
            subject = "A visit",
            body = "Thursday.",
        };
        await Tool(
            "messages_send",
            new
            {
                email,
                draftId = MessageService.MessageId,
                detail = Why,
                idempotencyKey = "conflict",
            }
        );
        Assert.NotNull(messages.Composed!.Email);
        Assert.Equal(MessageService.MessageId, messages.Composed.Draft?.Id);
    }

    [Fact]
    public async Task PreviousToolsAreNeitherListedNorCallable()
    {
        Configure([.. typeof(McpScopes).GetFields().Select(field => (string)field.GetValue(null)!)]);
        var names = (await Call("tools/list", new { }))
            .GetProperty("tools")
            .EnumerateArray()
            .Select(x => x.GetProperty("name").GetString()!)
            .ToArray();
        Assert.DoesNotContain(names, n => n.StartsWith("mail_") || n.StartsWith("sms_"));
        foreach (
            var name in "mail_search mail_get mail_thread_get mail_attachment_get mail_labels_list mail_drafts_list mail_draft_get mail_draft_create mail_draft_update mail_draft_delete mail_label_create mail_label_update mail_label_delete mail_modify mail_send mail_reply mail_forward mail_draft_send mail_trash sms_get sms_search sms_status sms_threads sms_draft_create sms_draft_update sms_link sms_reply sms_send".Split(
                ' '
            )
        )
        {
            await Tool(name, new { }, 403);
        }

        Assert.Empty(messages.Calls);
    }

    private static readonly string[] MailReadTools =
    [
        "messages_threads",
        "messages_status",
        "messages_search",
        "messages_get",
        "messages_thread_get",
        "messages_attachment_get",
        "messages_labels_list",
        "messages_drafts_list",
        "messages_draft_get",
    ];

    private static readonly string[] MailWriteTools =
    [
        "messages_link",
        "messages_status",
        "messages_draft_create",
        "messages_draft_update",
        "messages_label_create",
        "messages_label_update",
        "messages_label_delete",
        "messages_modify",
    ];

    // Sending and deleting email is a permission of its own.
    private static readonly string[] MailSendTools =
    [
        "messages_send",
        "messages_reply",
        "messages_forward",
        "messages_status",
        "messages_draft_delete",
        "messages_trash",
    ];

    private async Task<string[]> ToolNames() =>
        (await Call("tools/list", new { }))
            .GetProperty("tools")
            .EnumerateArray()
            .Select(tool => tool.GetProperty("name").GetString()!)
            .Where(name => name.StartsWith("messages_", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();

    [Fact]
    public async Task EachMailPermissionListsOnlyItsOwnTools()
    {
        Configure(McpScopes.EmailRead);
        Assert.Equal(MailReadTools.Order(StringComparer.Ordinal), await ToolNames());
        Configure(McpScopes.EmailWrite);
        Assert.Equal(MailWriteTools.Order(StringComparer.Ordinal), await ToolNames());
        Configure(McpScopes.EmailSend);
        Assert.Equal(MailSendTools.Order(StringComparer.Ordinal), await ToolNames());
        Configure(McpScopes.PlanningWrite, McpScopes.MemoryRead);
        Assert.Empty(await ToolNames());
    }

    [Fact]
    public async Task ReadingMailNeedsTheReadScopeAndLogsWhichEmailWasRead()
    {
        Configure(McpScopes.EmailSend, McpScopes.EmailWrite);
        await Tool("messages_search", new { query = "is:unread" }, 403);
        Assert.Empty(messages.Calls);

        Configure(McpScopes.EmailRead);
        var page = await Tool(
            "messages_search",
            new
            {
                source = "mailbox",
                query = "is:unread",
                labelIds = new[] { "INBOX" },
                limit = 5,
            }
        );
        Assert.False(page.TryGetProperty("isError", out var failed) && failed.GetBoolean());
        var search = Assert.IsType<MessageSearchRequestDto>(messages.Calls[^1]);
        Assert.Equal(("is:unread", 5), (search.Query, search.Limit));
        Assert.Equal(
            ("messages_search", "messages", "succeeded"),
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
        await Read("messages_get", new { remoteId = "msg1" }, "messages message=msg1");
        await Read("messages_thread_get", new { remoteThreadId = "thread1" }, "messages thread=thread1");
        await Read(
            "messages_attachment_get",
            new { remoteId = "msg1", partId = "1" },
            "messages message=msg1"
        );
        await Read("messages_labels_list", new { }, "messages");
        await Read("messages_drafts_list", new { mailbox = true, query = "subject:plan" }, "messages");
        await Read("messages_draft_get", new { remoteDraftId = "r-1" }, "messages draft=r-1");
        Assert.Equal(("msg1", "1"), Assert.IsType<(string, string)>(messages.Calls[3]));

        // Message IDs can come from email content. One that is not a plain ID never reaches the target.
        await Tool("messages_get", new { remoteId = "msg1 extra=1" });
        Assert.Equal("messages", activity.Last.Target);
        await Refused("messages_get", new { remoteId = "msg1", other = true }, "other");
    }

    [Fact]
    public async Task ManagingMailNeedsTheWriteScopeAndADetail()
    {
        const string detail = "The user asked to tidy the inbox.";
        var change = new
        {
            remoteIds = new[] { "msg1" },
            read = true,
            archived = true,
        };
        Configure(McpScopes.EmailRead, McpScopes.EmailSend);
        await Tool("messages_modify", new { change, detail }, 403);

        Configure(McpScopes.EmailWrite);
        await Refused("messages_modify", new { change }, "detail");
        await Tool("messages_modify", new { change, detail });
        Assert.Equal(
            ("messages_modify", "messages message=msg1", "succeeded"),
            (activity.Last.Action, activity.Last.Target, activity.Last.Status)
        );
        Assert.Equal(true, Assert.IsType<EmailModifyRequestDto>(messages.Calls[^1]).Archived);

        await Tool(
            "messages_modify",
            new { change = new { remoteThreadId = "thread1", starred = true }, detail }
        );
        Assert.Equal("messages thread=thread1", activity.Last.Target);

        await Tool(
            "messages_draft_create",
            new
            {
                idempotencyKey = "draft1",
                email = new
                {
                    body = "Draft text.",
                    subject = "Plan",
                    to = new[] { "a@example.test" },
                },
                detail,
            }
        );
        Assert.Equal(
            ("messages", $"Draft {MessageService.MessageId:D} saved. Nothing was sent."),
            (activity.Last.Target, activity.Last.Outcome)
        );
        await Tool(
            "messages_draft_create",
            new
            {
                idempotencyKey = "draft2",
                email = new
                {
                    body = "Draft text.",
                    itemKind = "event",
                    itemId = "event1",
                },
                detail,
            }
        );
        Assert.Equal("primary event=event1", activity.Last.Target);
        await Tool(
            "messages_draft_update",
            new
            {
                remoteDraftId = "r-7",
                email = new { version = 0, body = "Edited." },
                detail,
            }
        );
        Assert.Equal("messages draft=r-7", activity.Last.Target);

        await Tool("messages_label_create", new { label = new { name = "Projects" }, detail });
        Assert.Equal(
            ("messages label=Label_8", "Label created."),
            (activity.Last.Target, activity.Last.Outcome)
        );
        await Tool(
            "messages_label_update",
            new
            {
                labelId = "Label_8",
                label = new { name = "Archive" },
                detail,
            }
        );
        Assert.Equal("messages label=Label_8", activity.Last.Target);
        await Tool("messages_label_delete", new { labelId = "Label_8", detail });
        Assert.Equal("messages label=Label_8", activity.Last.Target);

        messages.Failure = new ApiErrorException("email_modify_denied");
        var denied = await Tool("messages_modify", new { change, detail });
        Assert.True(denied.GetProperty("isError").GetBoolean());
        Assert.Contains("Settings → Integrations", activity.Last.Outcome);
        Assert.Equal("failed", activity.Last.Status);
    }

    [Fact]
    public async Task SendingAndDeletingMailIsOnePermissionThatReadingAndOrganizingNeverInclude()
    {
        const string detail = "The user asked to remove the message.";
        var trash = new { trashed = true, remoteThreadId = "thread1" };
        Configure(McpScopes.EmailRead, McpScopes.EmailWrite, McpScopes.PlanningWrite);
        foreach (
            var (tool, arguments) in new (string, object)[]
            {
                ("messages_trash", new { trash, detail }),
                ("messages_draft_delete", new { remoteDraftId = "r-7", detail }),
                (
                    "messages_send",
                    new
                    {
                        idempotencyKey = "draft-send",
                        remoteDraftId = "r-7",
                        detail,
                    }
                ),
            }
        )
        {
            var refused = await Tool(tool, arguments, 403);
            Assert.Equal("FORBIDDEN", refused.GetProperty("code").GetString());
            Assert.Contains(
                McpScopes.EmailSend,
                refused.GetProperty("details").GetProperty("requiredScope").GetString()!
            );
        }
        Assert.Empty(messages.Calls);

        Configure(McpScopes.EmailSend);
        await Refused("messages_trash", new { trash }, "detail");
        await Tool("messages_trash", new { trash, detail });
        Assert.Equal(
            ("messages thread=thread1", "Moved to Trash."),
            (activity.Last.Target, activity.Last.Outcome)
        );
        await Tool("messages_draft_delete", new { remoteDraftId = "r-7", detail });
        Assert.Equal(("messages draft=r-7", "Draft deleted."), (activity.Last.Target, activity.Last.Outcome));
        Assert.Equal(2, messages.Calls.Count);
    }

    [Fact]
    public async Task RepliesForwardsAndDraftsAreSentOnlyWithTheSendScope()
    {
        const string detail = "The user asked to answer the sender.";
        var file = new { fileName = "sample.bin", base64 = Convert.ToBase64String(new byte[200 * 1024]) };
        Configure(McpScopes.EmailWrite, McpScopes.EmailRead);
        await Tool(
            "messages_reply",
            new
            {
                remoteId = "msg1",
                reply = new { text = "Thanks." },
                detail,
            },
            403
        );
        await Tool(
            "messages_forward",
            new
            {
                remoteId = "msg1",
                forward = new { to = new[] { "b@example.test" } },
                detail,
            },
            403
        );

        Configure(McpScopes.EmailSend);
        await Tool(
            "messages_reply",
            new
            {
                remoteId = "msg1",
                idempotencyKey = "reply-1",
                reply = new { text = "Thanks.", email = new { attachments = new[] { file } } },
                detail,
            }
        );
        Assert.Equal(
            ("messages_reply", "messages message=msg1"),
            (activity.Last.Action, activity.Last.Target)
        );
        Assert.Equal($"Message {MessageService.MessageId:D} is sent.", activity.Last.Outcome);
        Assert.Single(Assert.IsType<MessageReplyRequestDto>(messages.Calls[^1]).Email!.Attachments!);

        await Tool(
            "messages_forward",
            new
            {
                remoteId = "msg1",
                idempotencyKey = "forward-1",
                forward = new { to = new[] { "b@example.test" } },
                detail,
            }
        );
        Assert.Equal(
            ("messages message=msg1", $"Message {MessageService.MessageId:D} is sent."),
            (activity.Last.Target, activity.Last.Outcome)
        );
        await Tool(
            "messages_send",
            new
            {
                idempotencyKey = "draft-send",
                remoteDraftId = "r-7",
                detail,
            }
        );
        Assert.Equal(
            ("messages_send", "messages draft=r-7", "succeeded"),
            (activity.Last.Action, activity.Last.Target, activity.Last.Status)
        );
        await Refused(
            "messages_reply",
            new { remoteId = "msg1", reply = new { text = "Thanks." } },
            "detail"
        );

        // The upload bound covers the tools that carry files, and only with a scope that allows them.
        Configure(McpScopes.EmailWrite);
        await Tool(
            "messages_draft_create",
            new
            {
                idempotencyKey = "file-draft",
                email = new { body = "Files.", attachments = new[] { file } },
                detail,
            }
        );
        Assert.Equal("succeeded", activity.Last.Status);
        await Tool(
            "messages_modify",
            new
            {
                change = new { remoteIds = new[] { "msg1" }, read = true },
                detail = new string('x', 70_000),
            },
            400
        );
        Configure(McpScopes.EmailRead);
        await Tool("messages_search", new { query = new string('x', 70_000) }, 400);
    }
}
