using System.Text.Json;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.OpenAi;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Security.Constants;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

public sealed partial class MessageHostTests
{
    private const string Replay = "messages_reprocess";
    private const string Execute = "messages:reprocess";

    private static Task<HostAssistant> Replayer(World world) =>
        world.Assistant(
            Execute,
            McpScopes.EmailRead,
            McpScopes.EmailWrite,
            McpScopes.EmailSend,
            McpScopes.PlanningRead,
            McpScopes.PlanningWrite
        );

    [PlanningFact]
    public async Task ReprocessRequiresExplicitPermissionEvenForASender()
    {
        await using var world = await Start();
        var (_, accountId) = await world.Mailbox();
        var agent = await world.Assistant(McpScopes.EmailRead, McpScopes.EmailWrite, McpScopes.EmailSend);
        var args = new
        {
            accountId,
            channel = "email",
            detail = Why,
            idempotencyKey = "sample",
        };
        Assert.Equal(Execute, await agent.Missing(Replay, args));
        var limited = await world.Assistant(Execute, McpScopes.EmailRead, McpScopes.EmailWrite);
        Assert.Equal(
            McpScopes.EmailSend,
            Text(await limited.Refused("FORBIDDEN", Replay, args), "requiredScope")
        );
        var allowed = await Replayer(world);
        await allowed.Refused(
            "VALIDATION_ERROR",
            Replay,
            new
            {
                accountId,
                channel = "email",
                detail = Why,
            }
        );
        await allowed.Refused(
            "VALIDATION_ERROR",
            Replay,
            new
            {
                accountId,
                channel = "email",
                detail = Why,
                idempotencyKey = "sample",
                limit = 101,
            }
        );
        await allowed.Refused(
            "VALIDATION_ERROR",
            Replay,
            new
            {
                accountId,
                channel = "email",
                detail = Why,
                idempotencyKey = "sample",
                limit = 1,
                remoteIds = new[] { "one" },
            }
        );
    }

    [PlanningFact]
    public async Task ReprocessSmsUsesTheSameToolAndRequiresThePhonePermissions()
    {
        await using var world = await Start(SmsModes.Simulation);
        await HostPhone.Connect(world.Host, world.User, world.Id);
        await world.Page(
            "POST",
            "/api/messages/sms/simulation/inbound",
            new { text = "Is the zebra crossing open?", number = "+1 514 555 0120" }
        );
        await world.Look();
        var thread = Assert.Single(await world.Threads());
        var args = new
        {
            accountId = Text(thread.GetProperty("account"), "id"),
            channel = "sms",
            detail = Why,
            idempotencyKey = "phone",
        };
        var email = await Replayer(world);
        Assert.Equal(
            McpScopes.SmsRead,
            Text(await email.Refused("FORBIDDEN", Replay, args), "requiredScope")
        );
        var phone = await world.Assistant(
            Execute,
            McpScopes.SmsRead,
            McpScopes.SmsWrite,
            McpScopes.SmsSend,
            McpScopes.PlanningRead,
            McpScopes.PlanningWrite
        );
        var report = await phone.Call(Replay, args);
        var item = Assert.Single(report.GetProperty("items").EnumerateArray());
        Assert.Equal(Text((await world.In(thread))[0], "id"), Text(item, "messageId"));
        Assert.Equal("revalidated", Text(item.GetProperty("stages")[0], "status"));
        Assert.Equal(0, report.GetProperty("actions").GetInt32());
        Assert.Equal(0, report.GetProperty("modelCalls").GetInt32());
        Assert.DoesNotContain("zebra", report.GetRawText());
    }

    [PlanningFact]
    public async Task ReprocessRemoteIdsIsolatesFailuresAndFindsTheSameRecordForAnotherAssistant()
    {
        await using var world = await Start();
        var (mail, accountId) = await world.Mailbox();
        var ai = (OpenAiFake)world.Host.Services.GetRequiredService<IOpenAiService>();
        await world.Page(
            "PUT",
            "/api/messages/settings/ai",
            new
            {
                channel = "email",
                accountId,
                version = 0,
                allowed = true,
                noticeVersion = MessageNotices.Reading,
                sorting = true,
                creation = "automatic",
            }
        );
        world.Clock.Advance(TimeSpan.FromSeconds(1));
        var first = mail.Receives(Sam, "New message", "What do you think?");
        var second = mail.Receives(Sam, "Call", "Please call me tomorrow");
        var remoteIds = new[] { first.Id, "missing", second.Id };
        var asked = new
        {
            accountId,
            channel = "email",
            remoteIds,
            detail = Why,
            idempotencyKey = "selected",
        };
        const string task = """
            {"decision":"task","title":"Call Sam","notes":"Call tomorrow.","date":null,"start_time":null,"end_time":null,"location":null}
            """;
        ai.Outputs.Enqueue("invalid");
        ai.Outputs.Enqueue(task);
        var agent = await Replayer(world);
        var report = await agent.Call(Replay, asked);
        Assert.Equal(1, report.GetProperty("failed").GetInt32());
        Assert.Equal(1, report.GetProperty("created").GetInt32());
        var rows = report.GetProperty("items");
        Assert.Equal("openai_invalid_output", Text(rows[0].GetProperty("stages")[2], "reason"));
        Assert.Equal("missing", Text(rows[1].GetProperty("stages")[0], "reason"));
        var created = rows[2].GetProperty("stages")[2];
        Assert.Equal("created", Text(created, "status"));
        var id = rows[2].GetProperty("messageId").GetGuid();
        var other = await Replayer(world);
        ai.Outputs.Enqueue(task);
        var repeated = await other.Call(
            Replay,
            new
            {
                accountId,
                channel = "email",
                messageIds = new[] { id },
                detail = Why,
                idempotencyKey = "other",
            }
        );
        var stopped = repeated.GetProperty("items")[0].GetProperty("stages")[2];
        Assert.Equal("already_performed", Text(stopped, "duplicateMatch"));
        Assert.Equal(Text(created, "itemId"), Text(stopped, "itemId"));
        Assert.False(stopped.GetProperty("performed").GetBoolean());
        await world.Look();
        Assert.Equal(3, ai.Prompts.Count);
        Assert.Empty(mail.Sent);
        Assert.Equal(2, (await world.Threads()).Length);
    }

    [PlanningFact]
    public async Task ReprocessLastTenThroughMcpPreservesArrivalAndUsesFreshKeysOnly()
    {
        using var ai = new SyntheticResponses
        {
            Answer = """
                {"decision":"ignore","entry":null,"reason":"No action requested.","title":"","notes":"",
                 "preparation":null,"date":null,"start_time":null,"end_time":null,"location":null}
                """,
        };
        using var client = new HttpClient(ai);
        await using var world = await Start(responses: client);
        var (mail, accountId) = await world.Mailbox();
        var agent = await Replayer(world);
        await world.Page(
            "PUT",
            "/api/messages/settings/ai",
            new
            {
                channel = "email",
                version = 0,
                sorting = true,
                creation = "automatic",
            }
        );
        world.Clock.Advance(TimeSpan.FromSeconds(1));
        for (var i = 0; i < 6; i++)
        {
            mail.Receives(
                "updates@example.test",
                "Repository notice",
                "A pull request changed.",
                headers: [("List-Id", "project.example.test")]
            );
        }
        for (var i = 0; i < 2; i++)
        {
            mail.Receives(Sam, "Sale", "An offer", labels: ["INBOX", "UNREAD", "CATEGORY_PROMOTIONS"]);
        }
        var alert = mail.Receives(Sam, "Job alert", "Private sample of new openings");
        mail.Receives(Sam, "Application update", "We chose another candidate.");
        await world.Look();
        Assert.Equal(0, ai.Calls);
        var denied = await agent.Call(
            Replay,
            new
            {
                accountId,
                channel = "email",
                detail = Why,
                remoteIds = new[] { alert.Id },
                idempotencyKey = "before-consent",
            }
        );
        Assert.Equal("not_allowed", Text(denied.GetProperty("items")[0].GetProperty("stages")[2], "reason"));
        Assert.Equal(0, ai.Calls);
        await world.Page(
            "PUT",
            "/api/messages/settings/ai",
            new
            {
                channel = "email",
                accountId,
                version = 0,
                allowed = true,
                noticeVersion = MessageNotices.Reading,
                sorting = true,
                creation = "automatic",
            }
        );
        var before = await world.Threads();
        object Latest(string key) =>
            new
            {
                accountId,
                channel = "email",
                detail = Why,
                idempotencyKey = key,
            };
        foreach (var key in new[] { "first", "second" })
        {
            var calls = ai.Calls;
            var report = await agent.Call(Replay, Latest(key));
            Assert.DoesNotContain("Private sample", report.GetRawText());
            Assert.Equal(2, report.GetProperty("modelCalls").GetInt32());
            Assert.Equal(0, report.GetProperty("actions").GetInt32());
            var rows = report.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(10, rows.Length);
            Assert.All(rows, row =>
                Assert.Equal(
                    ["intake", "reply", "sorting", "review"],
                    row.GetProperty("stages").EnumerateArray().Select(stage => Text(stage, "stage"))
                )
            );
            Assert.Equal(6, rows.Count(row => Text(row.GetProperty("stages")[0], "reason") == "list"));
            Assert.Equal(2, rows.Count(row => Text(row.GetProperty("stages")[0], "reason") == "category"));
            Assert.Equal(2, rows.Count(row => Text(row.GetProperty("stages")[2], "status") == "ignored"));
            Assert.Equal(
                2,
                rows.Count(row =>
                    row.GetProperty("previousOutcomes")
                        .EnumerateArray()
                        .Any(step => Text(step, "reason") == "not_allowed")
                )
            );
            Assert.Equal(calls + 2, ai.Calls);
            Assert.Equal("https://api.openai.com/v1/responses", ai.LastUrl);
            var body = ai.LastBody!;
            Assert.False(body["store"]!.GetValue<bool>());
            Assert.True(body["text"]!["format"]!["strict"]!.GetValue<bool>());
            Assert.Equal("email_triage_v8", body["text"]!["format"]!["name"]!.GetValue<string>());
            Assert.Equal("sample-model", body["model"]!.GetValue<string>());
            Assert.Equal("low", body["reasoning"]!["effort"]!.GetValue<string>());
            var repeated = await agent.Call(Replay, Latest(key));
            Assert.Equal(
                report.GetProperty("interactionId").GetGuid(),
                repeated.GetProperty("interactionId").GetGuid()
            );
        }
        await world.Look();
        Assert.Equal(4, ai.Calls);
        Assert.Empty(mail.Sent);
        Assert.Equal(
            before.Sum(x => x.GetProperty("unread").GetInt32()),
            (await world.Threads()).Sum(x => x.GetProperty("unread").GetInt32())
        );
        Assert.Equal(10, mail.Search("is:unread", [], false).Length);
    }
}
