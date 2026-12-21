using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed partial class McpTransportTests
{
    private const string Key = "7b0d2c1e-sample-key";

    private static object NewTask(string title = "Pay the sample invoice") =>
        new
        {
            listId = "sample",
            title,
            description = "Sample",
            dueDate = (string?)null,
            completed = false,
        };

    private static JsonElement ErrorBody(JsonElement result) =>
        JsonSerializer.Deserialize<JsonElement>(
            result.GetProperty("content")[1].GetProperty("text").GetString()!
        );

    [Fact]
    public async Task ARepeatedTaskCreateWithTheSameKeyAndRequestReturnsTheOriginalResultOnce()
    {
        Configure(McpScopes.PlanningWrite);
        var first = await Tool(
            "task_create",
            new
            {
                task = NewTask(),
                detail = "Create it.",
                idempotencyKey = Key,
            }
        );
        Assert.Equal(1, tasks.Creates);
        Assert.False(
            first.TryGetProperty("_meta", out var meta) && meta.TryGetProperty("idempotentReplay", out _)
        );

        // A different detail and property order are the same request. The caller may retry after a timeout.
        var again = await Tool(
            "task_create",
            new
            {
                idempotencyKey = Key,
                detail = "Retry after a timeout.",
                task = NewTask(),
            }
        );
        Assert.Equal(1, tasks.Creates);
        Assert.Equal("created", again.GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Equal("created", again.GetProperty("structuredContent").GetProperty("result").GetString());
        Assert.True(again.GetProperty("_meta").GetProperty("idempotentReplay").GetBoolean());
        Assert.NotEqual(
            first.GetProperty("_meta").GetProperty("interactionId").GetGuid(),
            again.GetProperty("_meta").GetProperty("interactionId").GetGuid()
        );
        Assert.Equal("succeeded", activity.Last.Status);
        Assert.Contains("Nothing was created again", activity.Last.Outcome);

        // Without a key every call creates a record, as before.
        await Tool("task_create", new { task = NewTask(), detail = "No key." });
        await Tool("task_create", new { task = NewTask(), detail = "No key." });
        Assert.Equal(3, tasks.Creates);
    }

    [Fact]
    public async Task TheSameKeyWithADifferentRequestOrToolIsRejectedAndCreatesNothing()
    {
        Configure(McpScopes.PlanningWrite, McpScopes.KnowledgeWrite);
        await Tool(
            "task_create",
            new
            {
                task = NewTask(),
                detail = "Create it.",
                idempotencyKey = Key,
            }
        );
        var reused = await Tool(
            "task_create",
            new
            {
                task = NewTask("A different title"),
                detail = "Create it.",
                idempotencyKey = Key,
            }
        );
        Assert.True(reused.GetProperty("isError").GetBoolean());
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", ErrorBody(reused).GetProperty("code").GetString());
        Assert.Equal("failed", activity.Last.Status);
        Assert.Equal(1, tasks.Creates);

        var other = await Tool(
            "question_create",
            new
            {
                entry = new
                {
                    question = "Q?",
                    answer = (string?)null,
                    tags = Array.Empty<string>(),
                },
                detail = "Save it.",
                idempotencyKey = Key,
            }
        );
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", ErrorBody(other).GetProperty("code").GetString());
        Assert.DoesNotContain("create", questions.Calls);
        // The original entry is untouched, so the first request still replays.
        await Tool(
            "task_create",
            new
            {
                task = NewTask(),
                detail = "Again.",
                idempotencyKey = Key,
            }
        );
        Assert.Equal(1, tasks.Creates);
    }

    [Fact]
    public async Task EverySupportedCreateReplaysInsteadOfCreatingAgain()
    {
        Configure(McpScopes.PlanningWrite, McpScopes.KnowledgeWrite, McpScopes.MailSend);
        var email = new
        {
            to = new[] { "recipient@example.test" },
            subject = "Sample",
            body = "Body.",
        };
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await Tool(
                "mail_send",
                new
                {
                    email,
                    detail = "Send it.",
                    idempotencyKey = "mail-1",
                }
            );
            await Tool(
                "mail_reply",
                new
                {
                    reply = new { messageId = "m1", body = "Thanks." },
                    detail = "Reply.",
                    idempotencyKey = "mail-2",
                }
            );
            await Tool(
                "mail_forward",
                new
                {
                    forward = new { messageId = "m1", to = new[] { "recipient@example.test" } },
                    detail = "Forward.",
                    idempotencyKey = "mail-3",
                }
            );
            await Tool(
                "question_create",
                new
                {
                    entry = new
                    {
                        question = "Q?",
                        answer = (string?)null,
                        tags = Array.Empty<string>(),
                    },
                    detail = "Save.",
                    idempotencyKey = "q-1",
                }
            );
            await Tool(
                "event_create",
                new
                {
                    @event = new
                    {
                        id = "826721c630dd44abb1d7268f1e056134",
                        title = "E",
                        description = "",
                        zone = "America/Vancouver",
                        dueDate = "2026-12-18",
                    },
                    detail = "Block.",
                    idempotencyKey = "e-1",
                }
            );
            await Tool(
                "tasks_batch_create",
                new
                {
                    items = new[] { new { task = NewTask() } },
                    detail = "Batch.",
                    idempotencyKey = "b-1",
                }
            );
            await Tool(
                "questions_batch_create",
                new
                {
                    items = new[]
                    {
                        new
                        {
                            entry = new
                            {
                                question = "Q?",
                                answer = (string?)null,
                                tags = Array.Empty<string>(),
                            },
                        },
                    },
                    detail = "Batch.",
                    idempotencyKey = "b-2",
                }
            );
        }
        Assert.Equal(1, mail.Sends);
        Assert.Equal(1, calendar.Creates);
        Assert.Single(tasks.CreateBatches);
        Assert.Single(questions.Calls, call => call == "create");
        Assert.Single(questions.Calls, call => call == "create-batch");
        Assert.Single(mail.Calls, call => call is DayByDay.Models.Mail.Dtos.Mail.MailReplyRequestDto);
        Assert.Single(mail.Calls, call => call is DayByDay.Models.Mail.Dtos.Mail.MailForwardRequestDto);
    }

    [Fact]
    public async Task AnUncertainFailureKeepsTheKeyAndARejectedRequestFreesIt()
    {
        Configure(McpScopes.MailSend);
        var email = new
        {
            to = new[] { "recipient@example.test" },
            subject = "Sample",
            body = "Body.",
        };
        mail.Failure = new ApiErrorException("gmail_send_unconfirmed", 502);
        var lost = await Tool(
            "mail_send",
            new
            {
                email,
                detail = "Send.",
                idempotencyKey = "lost",
            }
        );
        Assert.Equal("PROVIDER_ERROR", ErrorBody(lost).GetProperty("code").GetString());
        mail.Failure = null;

        // Gmail might have sent it, so the key is not released and nothing is sent twice.
        var retry = await Tool(
            "mail_send",
            new
            {
                email,
                detail = "Send.",
                idempotencyKey = "lost",
            }
        );
        Assert.Equal("IDEMPOTENCY_KEY_IN_PROGRESS", ErrorBody(retry).GetProperty("code").GetString());
        Assert.Equal(1, mail.Sends);

        mail.Failure = new ApiErrorException("invalid_mail");
        await Tool(
            "mail_send",
            new
            {
                email,
                detail = "Send.",
                idempotencyKey = "rejected",
            }
        );
        mail.Failure = null;
        var fixedRequest = await Tool(
            "mail_send",
            new
            {
                email,
                detail = "Send.",
                idempotencyKey = "rejected",
            }
        );
        Assert.False(fixedRequest.TryGetProperty("isError", out var isError) && isError.GetBoolean());
        Assert.Equal(3, mail.Sends);
    }

    [Fact]
    public async Task AKeyExpiresAfter24HoursAndTheStoreHoldsNoRequestText()
    {
        Configure(McpScopes.PlanningWrite);
        await Tool(
            "task_create",
            new
            {
                task = NewTask("Private sample title"),
                detail = "Private sample detail.",
                idempotencyKey = Key,
            }
        );
        var file = Path.Combine(folder.FullName, "idempotency.json");
        var stored = await File.ReadAllTextAsync(file);
        Assert.DoesNotContain("Private sample", stored);
        Assert.DoesNotContain("Pay the", stored);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        }

        clock.Advance(TimeSpan.FromHours(23));
        await Tool(
            "task_create",
            new
            {
                task = NewTask("Private sample title"),
                detail = "x",
                idempotencyKey = Key,
            }
        );
        Assert.Equal(1, tasks.Creates);
        clock.Advance(TimeSpan.FromHours(2));
        await Tool(
            "task_create",
            new
            {
                task = NewTask("Private sample title"),
                detail = "x",
                idempotencyKey = Key,
            }
        );
        Assert.Equal(2, tasks.Creates);
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("tab\there")]
    public async Task AnInvalidKeyIsRejectedBeforeAnythingRuns(string key)
    {
        Configure(McpScopes.PlanningWrite);
        var body = await Tool(
            "task_create",
            new
            {
                task = NewTask(),
                detail = "Create.",
                idempotencyKey = key,
            },
            422
        );
        Assert.Equal("invalid_idempotency_key", activity.Last.Outcome);
        Assert.Equal("VALIDATION_ERROR", body.GetProperty("code").GetString());
        Assert.Equal(0, tasks.Creates);
    }

    [Fact]
    public async Task TheKeyLimitIs128CharactersAndOnlyCreatesAcceptAKey()
    {
        Configure(McpScopes.PlanningWrite);
        await Tool(
            "task_create",
            new
            {
                task = NewTask(),
                detail = "Create.",
                idempotencyKey = new string('k', 128),
            }
        );
        await Tool(
            "task_create",
            new
            {
                task = NewTask(),
                detail = "Create.",
                idempotencyKey = new string('k', 129),
            },
            422
        );
        Assert.Equal(1, tasks.Creates);
        await Tool(
            "task_delete",
            new
            {
                id = "t",
                listId = "l",
                etag = "e",
                detail = "Delete.",
                idempotencyKey = Key,
            },
            422
        );

        var tools = (await Call("tools/list", new { })).GetProperty("tools").EnumerateArray().ToArray();
        var withKey = tools
            .Where(tool =>
                tool.GetProperty("inputSchema")
                    .GetProperty("properties")
                    .TryGetProperty("idempotencyKey", out _)
            )
            .Select(tool => tool.GetProperty("name").GetString())
            .ToArray();
        Assert.Equal(
            [
                "attachment_add",
                "event_create",
                "task_create",
                "task_item_create",
                "task_items_batch_upsert",
                "tasks_batch_create",
            ],
            withKey.Order()
        );
    }
}
