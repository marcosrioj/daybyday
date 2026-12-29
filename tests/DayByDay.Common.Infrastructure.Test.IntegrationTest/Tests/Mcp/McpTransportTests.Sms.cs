using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Sms.Business.Message.Abstractions;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed partial class McpTransportTests
{
    private const string Why = "The user asked to write to the guest.";
    private static readonly string[] SmsReadTools = ["sms_get", "sms_search", "sms_status", "sms_threads"];
    private static readonly string[] SmsWriteTools = ["sms_draft_create", "sms_draft_update", "sms_link"];
    private static readonly string[] SmsSendTools = ["sms_reply", "sms_send"];

    private static object Draft(string text = "Bring your papers.", bool title = false) =>
        new
        {
            itemKind = "event",
            itemId = "event1",
            participantId = Texts.Guest,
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
        // Every other permission together opens none of them, and planning or mail never include a text message.
        Configure([
            .. typeof(McpScopes)
                .GetFields()
                .Select(field => (string)field.GetValue(null)!)
                .Where(scope => !scope.StartsWith("sms:")),
        ]);
        var others = (await Call("tools/list", new { })).GetProperty("tools").EnumerateArray();
        Assert.DoesNotContain(others, tool => tool.GetProperty("name").GetString()!.StartsWith("sms_"));
        await Tool("sms_threads", new { }, 403);
        await Tool("sms_send", new { }, 403);
        // Reading does not write, and writing a draft does not send it.
        Configure(McpScopes.SmsRead, McpScopes.SmsWrite);
        await Tool("sms_send", new { }, 403);
        await Tool("sms_reply", new { }, 403);
        Configure(McpScopes.SmsSend);
        await Tool("sms_get", new { threadId = Texts.Conversation }, 403);
        await Tool("sms_draft_create", new { }, 403);
        await Tool("sms_link", new { }, 403);
        Assert.Empty(sms.Calls);
    }

    [Fact]
    public async Task ReadingPassesTheFiltersAndWritesNoContentToTheActivity()
    {
        Configure(McpScopes.SmsRead);
        var page = await Tool(
            "sms_threads",
            new
            {
                itemKind = "event",
                itemId = "event1",
                participantId = Texts.Guest,
                unread = true,
                needsReview = true,
                offset = 5,
                limit = 10,
            }
        );
        Assert.Equal(new(null, true, true, Texts.Guest, "event", "event1", 5, 10), sms.Query);
        Assert.Equal(
            "Private title",
            page.GetProperty("structuredContent").GetProperty("items")[0].GetProperty("title").GetString()
        );
        await Tool("sms_search", new { query = "private words" });
        Assert.Equal(new("private words"), sms.Query);
        await Tool("sms_get", new { threadId = Texts.Conversation });
        Assert.Equal($"sms thread={Texts.Conversation:D}", activity.Last.Target);
        await Tool("sms_status", new { });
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
        await Refused("sms_draft_create", new { draft = Draft(), idempotencyKey = "draft-1" }, "detail");
        await Refused("sms_draft_create", new { draft = Draft(), detail = Why }, "idempotencyKey");
        await Refused(
            "sms_draft_create",
            new
            {
                draft = Draft(),
                detail = "Bearer SYNTHETIC",
                idempotencyKey = "draft-1",
            },
            "detail"
        );
        Assert.Empty(sms.Calls);

        // The title is a record of the planner.
        var titled = new
        {
            draft = Draft(title: true),
            detail = Why,
            idempotencyKey = "draft-title",
        };
        var refused = await Tool("sms_draft_create", titled);
        Assert.True(refused.GetProperty("isError").GetBoolean());
        Assert.Contains(McpScopes.PlanningRead, refused.GetRawText());
        Assert.Empty(sms.Calls);
        Configure(McpScopes.SmsWrite, McpScopes.PlanningRead);
        await Tool("sms_draft_create", titled);
        Assert.Equal(["draft"], sms.Calls);

        var saved = await Tool(
            "sms_draft_create",
            new
            {
                draft = Draft(),
                detail = Why,
                idempotencyKey = "draft-1",
            }
        );
        Assert.Equal(
            Texts.Approval,
            saved.GetProperty("structuredContent").GetProperty("preview").GetProperty("approval").GetString()
        );
        Assert.Equal("primary event=event1", activity.Last.Target);
        Assert.Equal($"Text message draft {Texts.Message:D} saved. Nothing was sent.", activity.Last.Outcome);
        Assert.Equal(Why, activity.Last.Detail);
        Assert.Equal(new("event", "event1", "Bring your papers.", Texts.Guest), sms.Drafted);
        // Somebody new is a number, and the activity keeps neither it nor the name.
        await Tool(
            "sms_draft_create",
            new
            {
                draft = new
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
            sms.Drafted
        );
        Assert.Equal("task=task1", activity.Last.Target);
        Assert.DoesNotContain("0120", JsonSerializer.Serialize(activity.Last with { Id = default }));
        Assert.DoesNotContain("Recruiter", JsonSerializer.Serialize(activity.Last));
        await Tool(
            "sms_draft_update",
            new
            {
                draftId = Texts.Message,
                draft = new { version = 1, text = "Bring your card." },
                detail = Why,
            }
        );
        Assert.Equal($"sms draft={Texts.Message:D}", activity.Last.Target);
        Assert.DoesNotContain("card", JsonSerializer.Serialize(activity.Last));
    }

    [Fact]
    public async Task AnAssistantLinksOneMoreTaskOrEventAndTakesTheLinkAway()
    {
        Configure(McpScopes.SmsWrite);
        object Link(string kind, string id, bool linked, string? detail = Why) =>
            new
            {
                threadId = Texts.Conversation,
                itemKind = kind,
                itemId = id,
                linked,
                detail,
            };
        await Refused("sms_link", Link("task", "task1", true, null), "detail");
        await Refused(
            "sms_link",
            new
            {
                threadId = Texts.Conversation,
                itemKind = "task",
                itemId = "task1",
                detail = Why,
            },
            "linked"
        );
        Assert.Empty(sms.Calls);

        await Tool("sms_link", Link("task", "task1", true));
        // The activity of the task shows it, and nothing of the conversation is in there.
        Assert.Equal("task=task1", activity.Last.Target);
        Assert.Equal("Linked to the text conversation. Nothing was sent.", activity.Last.Outcome);
        await Tool("sms_link", Link("event", "event1_20261228", false));
        Assert.Equal("primary event=event1_20261228", activity.Last.Target);
        Assert.Equal(
            [
                $"link task task1 {Texts.Conversation:D}",
                $"unlink event event1_20261228 {Texts.Conversation:D}",
            ],
            sms.Calls
        );

        foreach (
            var (failure, code, part) in new[]
            {
                (new ApiErrorException("sms_item_missing", 404), "NOT_FOUND", "no such task or event"),
                (new ApiErrorException("sms_link_limit", 409), "LIMIT_REACHED", "Take a link away first"),
                (new ApiErrorException("sms_first_item", 409), "VALIDATION_ERROR", "the link stays"),
                (new ApiErrorException("sms_occurrence_required", 409), "MESSAGE_BLOCKED", "one occurrence"),
                (new ApiErrorException("sms_own_conversation", 409), "MESSAGE_BLOCKED", "no participant"),
            }
        )
        {
            sms.Failure = failure;
            var result = await Failed("sms_link", Link("task", "task1", true));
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
                draftId = draft ?? Texts.Message,
                approval = approval ?? Texts.Approval,
                detail,
                idempotencyKey = key,
            };
        await Refused(
            "sms_send",
            new
            {
                draftId = Texts.Message,
                detail = Why,
                idempotencyKey = "send-1",
            },
            "approval"
        );
        await Refused(
            "sms_send",
            new
            {
                draftId = Texts.Message,
                approval = Texts.Approval,
                idempotencyKey = "send-1",
            },
            "detail"
        );
        await Refused(
            "sms_send",
            new
            {
                draftId = Texts.Message,
                approval = Texts.Approval,
                detail = Why,
            },
            "idempotencyKey"
        );
        await Refused("sms_send", Send("send-1", detail: new string('x', 2001)), "detail");
        Assert.Empty(sms.Calls);

        var first = await Tool("sms_send", Send("send-1"));
        var again = await Tool("sms_send", Send("send-1", detail: "The first answer never came."));
        Assert.Equal(["send"], sms.Calls);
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
            Assert.Equal("IDEMPOTENCY_KEY_REUSED", (await Failed("sms_send", other)).Code);
        }
        // Nor for another tool.
        Assert.Equal(
            "IDEMPOTENCY_KEY_REUSED",
            (
                await Failed(
                    "sms_reply",
                    new
                    {
                        threadId = Texts.Conversation,
                        reply = new { text = "Gate 4", approval = Texts.Approval },
                        detail = Why,
                        idempotencyKey = "send-1",
                    }
                )
            ).Code
        );
        Assert.Equal(["send"], sms.Calls);
        Assert.Equal(1, activity.Entries.Count(entry => entry.Outcome?.StartsWith("Text message ") == true));
    }

    [Fact]
    public async Task AReplyWithoutApprovalSendsNothingAndShowsWhatToApprove()
    {
        Configure(McpScopes.SmsSend);
        object Reply(string text, string? approval) =>
            new
            {
                threadId = Texts.Conversation,
                reply = new { text, approval },
                detail = Why,
                idempotencyKey = "reply-1",
            };
        var (code, message, body) = await Failed("sms_reply", Reply("Gate 4", null));
        Assert.Equal("APPROVAL_REQUIRED", code);
        Assert.StartsWith("Nothing was sent.", message);
        var details = body.GetProperty("details");
        Assert.Equal("Ana Sample: Gate 4", details.GetProperty("text").GetString());
        Assert.Equal(Texts.Approval, details.GetProperty("approval").GetString());
        // The activity keeps the sentence and not the message.
        Assert.DoesNotContain("Gate 4", JsonSerializer.Serialize(activity.Last));

        // The refused call did nothing, so its key still serves the approved one.
        var sent = await Tool("sms_reply", Reply("Gate 4", Texts.Approval));
        Assert.Equal("pending", sent.GetProperty("structuredContent").GetProperty("state").GetString());
        Assert.Equal($"sms thread={Texts.Conversation:D}", activity.Last.Target);
        Assert.Equal(
            $"Text message {Texts.Message:D} is pending. The worker sends a pending one.",
            activity.Last.Outcome
        );

        foreach (
            var (failure, expected, part) in new[]
            {
                (
                    new ApiErrorException("sms_approval_changed", 409),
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
                    new ApiErrorException("sms_blocked", 409)
                    {
                        Details = new Dictionary<string, object?> { ["reason"] = "no_consent" },
                    },
                    "MESSAGE_BLOCKED",
                    "no written consent"
                ),
                (
                    new ApiErrorException("sms_blocked", 409)
                    {
                        Details = new Dictionary<string, object?> { ["reason"] = "declined" },
                    },
                    "MESSAGE_BLOCKED",
                    "wanted no more messages"
                ),
                (
                    new ApiErrorException("sms_blocked", 409)
                    {
                        Details = new Dictionary<string, object?> { ["reason"] = "unanswered" },
                    },
                    "MESSAGE_BLOCKED",
                    "Wait for their answer"
                ),
                (
                    new ApiErrorException("sms_blocked", 409)
                    {
                        Details = new Dictionary<string, object?> { ["reason"] = "no_text" },
                    },
                    "MESSAGE_BLOCKED",
                    "Ask the user what to write"
                ),
                (
                    new ApiErrorException("sms_blocked", 409)
                    {
                        Details = new Dictionary<string, object?> { ["reason"] = "person_blocked" },
                    },
                    "MESSAGE_BLOCKED",
                    "Only the user can end that"
                ),
                (
                    new ApiErrorException("sms_blocked", 409)
                    {
                        Details = new Dictionary<string, object?> { ["reason"] = "sends_only" },
                    },
                    "MESSAGE_BLOCKED",
                    "takes no answers"
                ),
                (new ApiErrorException("sms_conversation_missing", 404), "NOT_FOUND", "not found"),
                (new ApiErrorException("sms_draft_sent", 409), "MESSAGE_BLOCKED", "sent before"),
            }
        )
        {
            sms.Failure = failure;
            var result = await Failed(
                "sms_reply",
                new
                {
                    threadId = Texts.Conversation,
                    reply = new { text = "Gate 4", approval = Texts.Approval },
                    detail = Why,
                    idempotencyKey = Guid.NewGuid().ToString(),
                }
            );
            Assert.Equal(expected, result.Code);
            Assert.Contains(part, result.Message);
        }
    }

    private sealed class Texts : ISmsService
    {
        public static readonly Guid Guest = Guid.NewGuid();
        public static readonly Guid Conversation = Guid.NewGuid();
        public static readonly Guid Message = Guid.NewGuid();
        public static readonly string Approval = new('a', 32);
        private static readonly DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

        private static readonly SmsPreviewResultDto Preview = new(
            "Ana Sample: Gate 4",
            "+1 *** *** 0120",
            18,
            1,
            "GSM-7",
            "USD",
            17_000,
            Approval,
            null
        );

        private static readonly SmsThreadSummaryDto Summary = new(
            Conversation,
            "guest",
            "event",
            "event1",
            "Private title",
            false,
            Now,
            null,
            [new("task", "task1", "Private task", null, null)],
            Guest,
            "Sam Guest",
            "open",
            Now,
            null,
            false,
            1,
            "Private words",
            "received",
            Now
        );

        public List<string> Calls { get; } = [];
        public SmsThreadQueryDto? Query { get; private set; }
        public SmsDraftRequestDto? Drafted { get; private set; }
        public ApiErrorException? Failure { get; set; }

        public Task<SmsStatusDto> Status(CancellationToken ct) =>
            Task.FromResult(
                new SmsStatusDto(
                    "simulation",
                    false,
                    null,
                    "2026-12-29",
                    new(true, true, true, true, true),
                    null,
                    null,
                    null,
                    null,
                    [
                        new(
                            Guest,
                            "Sam Guest",
                            "Sam Guest",
                            "+1 *** *** 0120",
                            "en",
                            true,
                            false,
                            false,
                            false,
                            false,
                            null,
                            1
                        ),
                    ],
                    "USD",
                    0,
                    30,
                    1,
                    0,
                    1,
                    180
                )
            );

        public Task<SmsThreadPageDto> Threads(SmsThreadQueryDto query, CancellationToken ct)
        {
            Query = query;
            return Task.FromResult(new SmsThreadPageDto([Summary], false, 1));
        }

        public Task<SmsThreadDto> Thread(Guid id, CancellationToken ct) =>
            Task.FromResult(new SmsThreadDto(Summary, [], false, null, null, Now));

        public Task<SmsDraftResultDto> CreateDraft(SmsDraftRequestDto request, CancellationToken ct)
        {
            Calls.Add("draft");
            Drafted = request;
            return Task.FromResult(new SmsDraftResultDto(Message, Conversation, Guest, 1, Preview));
        }

        public Task<SmsDraftResultDto> UpdateDraft(
            Guid id,
            SmsDraftUpdateRequestDto request,
            CancellationToken ct
        )
        {
            Calls.Add("update");
            return Task.FromResult(
                new SmsDraftResultDto(id, Conversation, Guest, request.Version + 1, Preview)
            );
        }

        public Task<SmsSendResultDto> SendDraft(Guid id, SmsSendRequestDto request, CancellationToken ct)
        {
            Calls.Add("send");
            return Task.FromResult(new SmsSendResultDto(id, Conversation, "pending", Preview));
        }

        public Task<SmsSendResultDto> Reply(Guid id, SmsReplyRequestDto request, CancellationToken ct)
        {
            if (Failure != null)
            {
                throw Failure;
            }
            if (request.Approval == null)
            {
                throw new ApiErrorException("sms_approval_required", 409)
                {
                    Details = new Dictionary<string, object?>
                    {
                        ["text"] = Preview.Text,
                        ["recipient"] = Preview.MaskedRecipient,
                        ["approval"] = Preview.Approval,
                    },
                };
            }
            Calls.Add("reply");
            return Task.FromResult(new SmsSendResultDto(Message, id, "pending", Preview));
        }

        // No assistant reaches the rest: phones, participants, consents and reminders are the user's own to change.
        public Task<Guid> StartVerification(SmsVerificationRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> ResendVerification(Guid id, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> CheckVerification(
            Guid id,
            SmsVerificationCheckRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<bool> Disconnect(CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> Configure(SmsSettingsRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<SmsItemDto> Item(string itemKind, string itemId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> SetReminder(
            string itemKind,
            string itemId,
            SmsReminderRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        Task<SmsPreviewResultDto> ISmsService.Preview(SmsPreviewRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> UpdateParticipant(
            Guid id,
            SmsParticipantUpdateRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<bool> RemoveParticipant(Guid id, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> BlockParticipant(Guid id, SmsBlockRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> DecideSuggestion(
            Guid messageId,
            SmsSuggestionRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<SmsConsentDto[]> Consents(Guid participantId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<Guid> RecordConsent(
            Guid participantId,
            SmsConsentRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<bool> LinkThread(
            Guid id,
            string itemKind,
            string itemId,
            SmsLinkRequestDto request,
            CancellationToken ct
        )
        {
            if (Failure != null)
            {
                throw Failure;
            }
            Calls.Add($"{(request.Linked ? "link" : "unlink")} {itemKind} {itemId} {id:D}");
            return Task.FromResult(true);
        }

        public Task<bool> ChangeThread(Guid id, SmsThreadChangeRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<SmsReviewPageDto> Reviews(int offset, int limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> ReviewMessage(Guid id, CancellationToken ct) => throw new NotSupportedException();

        public Task<SmsDeliveryDto> Delivery(Guid messageId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<SmsDraftDto> Draft(Guid id, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> DeleteDraft(Guid id, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> Run(CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> Simulate(SmsSimulationRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
