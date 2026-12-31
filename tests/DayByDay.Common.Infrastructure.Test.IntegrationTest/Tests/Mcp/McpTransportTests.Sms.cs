using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Sms;
using DayByDay.Models.Security.Constants;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed partial class McpTransportTests
{
    private const string Why = "The user asked to write to the guest.";
    private static readonly string[] SmsReadTools =
    [
        "messages_draft_get",
        "messages_drafts_list",
        "messages_get",
        "messages_search",
        "messages_status",
        "messages_thread_get",
        "messages_threads",
    ];
    private static readonly string[] SmsWriteTools =
    [
        "messages_draft_create",
        "messages_draft_delete",
        "messages_draft_update",
        "messages_link",
        "messages_status",
    ];
    private static readonly string[] SmsSendTools = ["messages_reply", "messages_send", "messages_status"];

    private static object Draft(string text = "Bring your papers.", bool title = false) =>
        new
        {
            itemKind = "event",
            itemId = "event1",
            participantId = MessageService.Guest,
            text,
            includeTitle = title,
        };

    [Fact]
    public async Task TextMessagesNeedTheirOwnThreePermissions()
    {
        foreach (
            var (scope, names) in new[]
            {
                (McpScopes.SmsRead, SmsReadTools),
                (McpScopes.SmsWrite, SmsWriteTools),
                (McpScopes.SmsSend, SmsSendTools),
            }
        )
        {
            Configure(scope);
            var tools = (await Call("tools/list", new { })).GetProperty("tools").EnumerateArray();
            Assert.Equal(names, tools.Select(tool => tool.GetProperty("name").GetString()).Order());
        }
        Configure(McpScopes.PlanningRead, McpScopes.MemoryRead);
        await Tool("messages_threads", new { }, 403);
        await Tool("messages_send", new { }, 403);
        // Reading does not write, and writing a draft does not send it.
        Configure(McpScopes.SmsRead, McpScopes.SmsWrite);
        await Tool("messages_send", new { }, 403);
        await Tool("messages_reply", new { }, 403);
        Configure(McpScopes.SmsSend);
        await Tool("messages_thread_get", new { threadId = MessageService.Conversation }, 403);
        await Tool("messages_draft_create", new { }, 403);
        await Tool("messages_link", new { }, 403);
        Assert.Empty(messages.Calls);
    }

    [Fact]
    public async Task ReadingPassesTheFiltersAndWritesNoContentToTheActivity()
    {
        Configure(McpScopes.SmsRead);
        var page = await Tool(
            "messages_threads",
            new
            {
                itemKind = "event",
                itemId = "event1",
                participantId = MessageService.Guest,
                unread = true,
                needsReview = true,
                linkedOnly = true,
                offset = 5,
                limit = 10,
            }
        );
        Assert.Equal(
            new(null, true, true, MessageService.Guest, "event", "event1", 5, 10, LinkedOnly: true),
            messages.Query
        );
        Assert.Equal(
            "Private title",
            page.GetProperty("structuredContent").GetProperty("items")[0].GetProperty("title").GetString()
        );
        await Tool("messages_search", new { query = "private words" });
        Assert.Equal(new("private words"), messages.Query);
        await Tool("messages_thread_get", new { threadId = MessageService.Conversation });
        Assert.Equal($"messages thread={MessageService.Conversation:D}", activity.Last.Target);
        await Tool("messages_status", new { });
        Assert.All(activity.Entries.TakeLast(4), entry =>
        {
            Assert.Equal("succeeded", entry.Status);
            Assert.DoesNotContain("rivate", JsonSerializer.Serialize(entry));
            Assert.DoesNotContain("Sam", JsonSerializer.Serialize(entry));
        });
    }

    [Fact]
    public async Task ADraftNeedsItsReasonAndItsKeyAndTheTitleNeedsPlanning()
    {
        Configure(McpScopes.SmsWrite);
        await Refused("messages_draft_create", new { sms = Draft(), idempotencyKey = "draft-1" }, "detail");
        await Refused("messages_draft_create", new { sms = Draft(), detail = Why }, "idempotencyKey");
        await Refused(
            "messages_draft_create",
            new
            {
                sms = Draft(),
                detail = "Bearer SYNTHETIC",
                idempotencyKey = "draft-1",
            },
            "detail"
        );
        Assert.Empty(messages.Calls);

        // The title is a record of the planner.
        var titled = new
        {
            sms = Draft(title: true),
            detail = Why,
            idempotencyKey = "draft-title",
        };
        messages.Failure = ApiErrorException.MissingScope(McpScopes.PlanningRead);
        var refused = await Tool("messages_draft_create", titled);
        messages.Failure = null;
        Assert.True(refused.GetProperty("isError").GetBoolean());
        Assert.Contains(McpScopes.PlanningRead, refused.GetRawText());
        Assert.Empty(messages.Calls);
        Configure(McpScopes.SmsWrite, McpScopes.PlanningRead);
        await Tool("messages_draft_create", titled);
        Assert.Equal("draft", Assert.Single(messages.Calls));

        var saved = await Tool(
            "messages_draft_create",
            new
            {
                sms = Draft(),
                detail = Why,
                idempotencyKey = "draft-1",
            }
        );
        Assert.Equal(
            MessageService.Approval,
            saved
                .GetProperty("structuredContent")
                .GetProperty("preview")
                .GetProperty("sms")
                .GetProperty("approval")
                .GetString()
        );
        Assert.Equal("primary event=event1", activity.Last.Target);
        Assert.Equal($"Draft {MessageService.MessageId:D} saved. Nothing was sent.", activity.Last.Outcome);
        Assert.Equal(Why, activity.Last.Detail);
        Assert.Equal(new("event", "event1", "Bring your papers.", MessageService.Guest), messages.Drafted);
        // Somebody new is a number, and the activity keeps neither it nor the name.
        await Tool(
            "messages_draft_create",
            new
            {
                sms = new
                {
                    itemKind = "task",
                    itemId = "task1",
                    number = "+1 514 555 0120",
                    name = "Sam Recruiter",
                    text = "Is the position open?",
                },
                detail = Why,
                idempotencyKey = "draft-2",
            }
        );
        Assert.Equal(
            new("task", "task1", "Is the position open?", null, "+1 514 555 0120", "Sam Recruiter"),
            messages.Drafted
        );
        Assert.Equal("task=task1", activity.Last.Target);
        Assert.DoesNotContain("0120", JsonSerializer.Serialize(activity.Last with { Id = default }));
        Assert.DoesNotContain("Recruiter", JsonSerializer.Serialize(activity.Last));
        await Tool(
            "messages_draft_update",
            new
            {
                draftId = MessageService.MessageId,
                sms = new { version = 1, text = "Bring your card." },
                detail = Why,
            }
        );
        Assert.Equal($"messages draft={MessageService.MessageId:D}", activity.Last.Target);
        Assert.DoesNotContain("card", JsonSerializer.Serialize(activity.Last));
    }

    [Fact]
    public async Task AnAssistantLinksOneMoreTaskOrEventAndTakesTheLinkAway()
    {
        Configure(McpScopes.SmsWrite);
        object Link(string kind, string id, bool linked, string? detail = Why) =>
            new
            {
                threadId = MessageService.Conversation,
                itemKind = kind,
                itemId = id,
                linked,
                detail,
            };
        await Refused("messages_link", Link("task", "task1", true, null), "detail");
        await Refused(
            "messages_link",
            new
            {
                threadId = MessageService.Conversation,
                itemKind = "task",
                itemId = "task1",
                detail = Why,
            },
            "linked"
        );
        Assert.Empty(messages.Calls);

        await Tool("messages_link", Link("task", "task1", true));
        // The activity of the task shows it, and nothing of the conversation is in there.
        Assert.Equal("task=task1", activity.Last.Target);
        Assert.Equal("Linked to the conversation. Nothing was sent.", activity.Last.Outcome);
        await Tool("messages_link", Link("event", "event1_20261228", false));
        Assert.Equal("primary event=event1_20261228", activity.Last.Target);
        Assert.Equal(
            [
                $"link task task1 {MessageService.Conversation:D}",
                $"unlink event event1_20261228 {MessageService.Conversation:D}",
            ],
            messages.Calls.Cast<string>()
        );

        foreach (
            var (failure, code, part) in new[]
            {
                (new ApiErrorException("message_record_missing", 404), "NOT_FOUND", "no such task or event"),
                (new ApiErrorException("message_link_limit", 409), "LIMIT_REACHED", "Take a link away first"),
                (new ApiErrorException("message_first_record", 409), "VALIDATION_ERROR", "the link stays"),
                (
                    new ApiErrorException("message_occurrence_required", 409),
                    "MESSAGE_BLOCKED",
                    "one occurrence"
                ),
                (new ApiErrorException("message_own_thread", 409), "MESSAGE_BLOCKED", "no participant"),
            }
        )
        {
            messages.Failure = failure;
            var result = await Failed("messages_link", Link("task", "task1", true));
            Assert.Equal(code, result.Code);
            Assert.Contains(part, result.Message);
        }
    }

    [Fact]
    public async Task OneKeySendsOneMessageAndAnotherRequestWithItConflicts()
    {
        Configure(McpScopes.SmsSend);
        object Send(string key, Guid? draft = null, string? approval = null, string detail = Why) =>
            new
            {
                draftId = draft ?? MessageService.MessageId,
                approval = approval ?? MessageService.Approval,
                detail,
                idempotencyKey = key,
            };
        messages.Failure = ApiErrorException.Rejected(
            "invalid_message",
            "approval",
            "Read the draft before sending."
        );
        await Refused(
            "messages_send",
            new
            {
                draftId = MessageService.MessageId,
                detail = Why,
                idempotencyKey = "send-1",
            },
            "approval"
        );
        await Refused(
            "messages_send",
            new
            {
                draftId = MessageService.MessageId,
                approval = MessageService.Approval,
                idempotencyKey = "send-1",
            },
            "detail"
        );
        await Refused(
            "messages_send",
            new
            {
                draftId = MessageService.MessageId,
                approval = MessageService.Approval,
                detail = Why,
            },
            "idempotencyKey"
        );
        await Refused("messages_send", Send("send-1", detail: new string('x', 2001)), "detail");
        messages.Failure = null;
        Assert.Empty(messages.Calls);

        var first = await Tool("messages_send", Send("send-1"));
        var again = await Tool("messages_send", Send("send-1", detail: "The first answer never came."));
        Assert.Equal("send", Assert.Single(messages.Calls));
        Assert.True(again.GetProperty("_meta").GetProperty("idempotentReplay").GetBoolean());
        Assert.Equal(
            first.GetProperty("structuredContent").GetRawText(),
            again.GetProperty("structuredContent").GetRawText()
        );
        Assert.Equal("pending", first.GetProperty("structuredContent").GetProperty("state").GetString());
        foreach (
            var other in new[]
            {
                Send("send-1", draft: Guid.NewGuid()),
                Send("send-1", approval: new string('b', 32)),
            }
        )
        {
            Assert.Equal("IDEMPOTENCY_KEY_REUSED", (await Failed("messages_send", other)).Code);
        }
        // Nor for another tool.
        Assert.Equal(
            "IDEMPOTENCY_KEY_REUSED",
            (
                await Failed(
                    "messages_reply",
                    new
                    {
                        threadId = MessageService.Conversation,
                        reply = new { text = "Gate 4", approval = MessageService.Approval },
                        detail = Why,
                        idempotencyKey = "send-1",
                    }
                )
            ).Code
        );
        Assert.Equal("send", Assert.Single(messages.Calls));
        Assert.Equal(1, activity.Entries.Count(entry => entry.Outcome?.StartsWith("Message ") == true));
    }

    [Fact]
    public async Task AReplyWithoutApprovalSendsNothingAndShowsWhatToApprove()
    {
        Configure(McpScopes.SmsSend);
        object Reply(string text, string? approval) =>
            new
            {
                threadId = MessageService.Conversation,
                reply = new { text, approval },
                detail = Why,
                idempotencyKey = "reply-1",
            };
        var (code, message, body) = await Failed("messages_reply", Reply("Gate 4", null));
        Assert.Equal("APPROVAL_REQUIRED", code);
        Assert.StartsWith("Nothing was sent.", message);
        var details = body.GetProperty("details");
        Assert.Equal("Ana Sample: Gate 4", details.GetProperty("text").GetString());
        Assert.Equal(MessageService.Approval, details.GetProperty("approval").GetString());
        // The activity keeps the sentence and not the message.
        Assert.DoesNotContain("Gate 4", JsonSerializer.Serialize(activity.Last));

        // The refused call did nothing, so its key still serves the approved one.
        var sent = await Tool("messages_reply", Reply("Gate 4", MessageService.Approval));
        Assert.Equal("pending", sent.GetProperty("structuredContent").GetProperty("state").GetString());
        Assert.Equal($"messages thread={MessageService.Conversation:D}", activity.Last.Target);
        Assert.Equal($"Message {MessageService.MessageId:D} is pending.", activity.Last.Outcome);

        foreach (
            var (failure, expected, part) in new[]
            {
                (
                    new ApiErrorException("message_approval_changed", 409),
                    "APPROVAL_REQUIRED",
                    "not the one that was approved"
                ),
                (
                    new ApiErrorException("sms_opted_out", 409),
                    "MESSAGE_BLOCKED",
                    "Never look for another way"
                ),
                (new ApiErrorException("sms_stopped", 409), "MESSAGE_BLOCKED", "stopped every text message"),
                (
                    new ApiErrorException("message_blocked", 409)
                    {
                        Details = new Dictionary<string, object?> { ["reason"] = "no_consent" },
                    },
                    "MESSAGE_BLOCKED",
                    "no written consent"
                ),
                (
                    new ApiErrorException("message_blocked", 409)
                    {
                        Details = new Dictionary<string, object?> { ["reason"] = "declined" },
                    },
                    "MESSAGE_BLOCKED",
                    "wanted no more messages"
                ),
                (
                    new ApiErrorException("message_blocked", 409)
                    {
                        Details = new Dictionary<string, object?> { ["reason"] = "unanswered" },
                    },
                    "MESSAGE_BLOCKED",
                    "Wait for their answer"
                ),
                (
                    new ApiErrorException("message_blocked", 409)
                    {
                        Details = new Dictionary<string, object?> { ["reason"] = "no_text" },
                    },
                    "MESSAGE_BLOCKED",
                    "Ask the user what to write"
                ),
                (
                    new ApiErrorException("message_blocked", 409)
                    {
                        Details = new Dictionary<string, object?> { ["reason"] = "person_blocked" },
                    },
                    "MESSAGE_BLOCKED",
                    "Only the user can end that"
                ),
                (
                    new ApiErrorException("message_blocked", 409)
                    {
                        Details = new Dictionary<string, object?> { ["reason"] = "sends_only" },
                    },
                    "MESSAGE_BLOCKED",
                    "takes no answers"
                ),
                (new ApiErrorException("message_thread_missing", 404), "NOT_FOUND", "not found"),
                (new ApiErrorException("message_draft_sent", 409), "MESSAGE_BLOCKED", "sent before"),
            }
        )
        {
            messages.Failure = failure;
            var result = await Failed(
                "messages_reply",
                new
                {
                    threadId = MessageService.Conversation,
                    reply = new { text = "Gate 4", approval = MessageService.Approval },
                    detail = Why,
                    idempotencyKey = Guid.NewGuid().ToString(),
                }
            );
            Assert.Equal(expected, result.Code);
            Assert.Contains(part, result.Message);
        }
    }
}
