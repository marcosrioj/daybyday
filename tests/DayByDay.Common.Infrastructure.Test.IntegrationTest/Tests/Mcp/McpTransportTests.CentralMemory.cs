using System.Text.Json;
using DayByDay.Api.Mcp;
using DayByDay.Models.Security.Constants;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

// The question about the central memory in today_context, and the read that a write of a confirmed connection needs.
public sealed partial class McpTransportTests
{
    private const string Due = "Is DayByDay your central memory?";
    private static readonly object Form = new { elicitation = new { } };

    private Task<JsonElement> Today(object? capabilities, object? responses = null) =>
        Modern(
            "tools/call",
            new Dictionary<string, object?>
            {
                ["name"] = "today_context",
                ["arguments"] = new { zone = "UTC" },
            }
                .Concat(
                    responses == null
                        ? []
                        : new Dictionary<string, object?>
                        {
                            ["inputResponses"] = new { central_memory = responses },
                        }
                )
                .ToDictionary(),
            capabilities
        );

    private static JsonElement Assistant(JsonElement result)
    {
        Assert.False(
            result.TryGetProperty("isError", out var failed) && failed.GetBoolean(),
            result.GetRawText()
        );
        return result.GetProperty("structuredContent").GetProperty("assistant");
    }

    [Theory]
    [InlineData("yes", true)]
    [InlineData("no", false)]
    public async Task AFormAsksTheUserAndTheRepeatedCallSavesTheAnswer(string choice, bool confirmed)
    {
        Configure(McpScopes.PlanningRead);
        oauth.Question = Due;
        var asked = await Today(Form);
        Assert.Equal("input_required", asked.GetProperty("resultType").GetString());
        var form = Assert.Single(asked.GetProperty("inputRequests").EnumerateObject());
        Assert.Equal("central_memory", form.Name);
        Assert.Equal("elicitation/create", form.Value.GetProperty("method").GetString());
        var fields = form.Value.GetProperty("params");
        Assert.Equal(Due, fields.GetProperty("message").GetString());
        var schema = fields.GetProperty("requestedSchema");
        Assert.Equal(
            ["answer"],
            schema.GetProperty("required").EnumerateArray().Select(item => item.GetString())
        );
        var answer = Assert.Single(schema.GetProperty("properties").EnumerateObject()).Value;
        Assert.Equal(
            ["yes", "no"],
            answer.GetProperty("oneOf").EnumerateArray().Select(item => item.GetProperty("const").GetString())
        );
        // Nothing is chosen for the user, no state is left with the client, and no call is left open in the activity.
        Assert.False(answer.TryGetProperty("default", out _));
        Assert.False(asked.TryGetProperty("requestState", out _));
        Assert.Empty(activity.Entries);

        var assistant = Assistant(
            await Today(Form, new { action = "accept", content = new { answer = choice } })
        );
        Assert.Equal([confirmed], oauth.Answers);
        Assert.Equal(confirmed, assistant.GetProperty("centralMemory").GetBoolean());
        Assert.Equal(JsonValueKind.Null, assistant.GetProperty("question").ValueKind);
        Assert.Equal("succeeded", Assert.Single(activity.Entries).Status);
    }

    public static TheoryData<object> NoAnswers() =>
        new()
        {
            new { action = "decline" },
            new { action = "cancel" },
            new { action = "accept" },
            new { action = "accept", content = new { answer = "maybe" } },
            new { action = "accept", content = new { answer = true } },
            new { action = "accept", content = new { other = "yes" } },
            new { action = "decline", content = new { answer = "yes" } },
        };

    [Theory]
    [MemberData(nameof(NoAnswers), DisableDiscoveryEnumeration = true)]
    public async Task AFormWithoutAnAnswerChangesNothingAndTheCallWorks(object response)
    {
        Configure(McpScopes.PlanningRead);
        var assistant = Assistant(await Today(Form, response));
        Assert.Empty(oauth.Answers);
        Assert.Equal(JsonValueKind.Null, assistant.GetProperty("centralMemory").ValueKind);
        Assert.Equal("succeeded", Assert.Single(activity.Entries).Status);
    }

    [Fact]
    public async Task ALateAnswerChangesNothingAndTheCallWorks()
    {
        Configure(McpScopes.PlanningRead);
        oauth.Accepts = false;
        var assistant = Assistant(
            await Today(Form, new { action = "accept", content = new { answer = "yes" } })
        );
        Assert.Equal(JsonValueKind.Null, assistant.GetProperty("centralMemory").ValueKind);
    }

    // A client that cannot show a form gets the question as text for its user.
    [Fact]
    public async Task AClientWithoutFormsReceivesTheQuestionAsText()
    {
        Configure(McpScopes.PlanningRead);
        foreach (
            var call in new Func<Task<JsonElement>>[]
            {
                () => Today(new { }),
                () => Today(new { elicitation = new { url = new { } } }),
                () => Call("tools/call", new { name = "today_context", arguments = new { zone = "UTC" } }),
            }
        )
        {
            oauth.Question = Due;
            Assert.Equal(Due, Assistant(await call()).GetProperty("question").GetString());
            // It was asked once, so the next call has nothing to ask.
            Assert.Equal(JsonValueKind.Null, Assistant(await call()).GetProperty("question").ValueKind);
        }
        Assert.All(oauth.Asked, Assert.False);
        Assert.Equal(6, oauth.Asked.Count);
        Assert.All(activity.Entries, entry => Assert.Equal("succeeded", entry.Status));
    }

    [Fact]
    public async Task OnlyTodayContextAsksAndOnlyWithValidArguments()
    {
        Configure(McpScopes.PlanningRead, McpScopes.MemoryRead);
        oauth.Question = Due;
        foreach (var name in new[] { "tasks_list", "questions_list" })
        {
            await Modern("tools/call", new { name, arguments = new { } }, Form);
        }
        await Modern("tools/call", new { name = "today_context", arguments = new { zone = 1 } }, Form);
        Assert.Equal("failed", activity.Last.Status);
        Assert.Empty(oauth.Asked);
        Assert.Equal(Due, oauth.Question);
    }

    [Fact]
    public async Task AQuestionThatFailsFailsTheCallWithAnEntryInTheActivity()
    {
        Configure(McpScopes.PlanningRead);
        oauth.Failure = new InvalidOperationException("private text");
        var failed = await Today(Form);
        Assert.True(failed.GetProperty("isError").GetBoolean());
        Assert.DoesNotContain("private text", failed.GetRawText());
        Assert.Equal("failed", Assert.Single(activity.Entries).Status);
    }

    [Fact]
    public async Task TodayContextCarriesTheAnswerAndTheRulesOfTheUser()
    {
        oauth.Confirmed = true;
        access.Rules = "Speak French.";
        Configure(McpScopes.PlanningRead);
        var assistant = Assistant(await Today(null));
        Assert.True(assistant.GetProperty("centralMemory").GetBoolean());
        Assert.Equal("Speak French.", assistant.GetProperty("rules").GetString());

        oauth.Confirmed = false;
        access.Rules = "";
        Configure(McpScopes.PlanningRead);
        assistant = Assistant(await Today(null));
        Assert.False(assistant.GetProperty("centralMemory").GetBoolean());
        Assert.Equal(JsonValueKind.Null, assistant.GetProperty("rules").ValueKind);
    }

    [Theory]
    [InlineData(true, "are encrypted in the database with a key of their own")]
    [InlineData(false, "are not encrypted yet. Tell them once that they can create their key under Settings")]
    public async Task TodayContextSaysHowTheAnswersAreKept(bool encrypted, string text)
    {
        encryption.Encrypted = encrypted;
        Configure(McpScopes.MemoryRead);
        Assert.Contains(text, Assistant(await Today(null)).GetProperty("encryption").GetString());
    }

    private Task<JsonElement> CreateTask() =>
        Tool(
            "task_create",
            new
            {
                task = NewTask(),
                detail = "The user asked for a task.",
                idempotencyKey = "memory-1",
            }
        );

    [Fact]
    public async Task AConfirmedConnectionReadsTheQuestionsAndAnswersBeforeItWrites()
    {
        oauth.Confirmed = true;
        Configure(
            McpScopes.PlanningRead,
            McpScopes.PlanningWrite,
            McpScopes.MemoryRead,
            McpScopes.MemoryWrite
        );
        var refused = await CreateTask();
        Assert.True(refused.GetProperty("isError").GetBoolean());
        var message = refused.GetProperty("content")[0].GetProperty("text").GetString()!;
        Assert.StartsWith("Nothing was saved.", message);
        Assert.Contains("with questions_list, then repeat this call", message);
        var error = JsonSerializer.Deserialize<JsonElement>(
            refused.GetProperty("content")[1].GetProperty("text").GetString()!
        );
        Assert.Equal("CONTEXT_REQUIRED", error.GetProperty("code").GetString());
        Assert.Equal("questions_list", error.GetProperty("details").GetProperty("tool").GetString());
        Assert.Equal(0, tasks.Creates);
        // The key is still free, and the activity keeps the refusal.
        Assert.Equal("[]", records.Dump());
        Assert.Equal(
            ("task_create", "failed", message),
            (activity.Last.Action, activity.Last.Status, activity.Last.Outcome)
        );

        await Tool(
            "question_create",
            new
            {
                entry = new { question = "Which city?", answer = "Vancouver" },
                detail = "The user said so.",
            }
        );
        Assert.Equal("failed", activity.Last.Status);
        Assert.Null(questions.Entry);

        access.Read = true;
        var saved = await CreateTask();
        Assert.False(
            saved.TryGetProperty("isError", out var failed) && failed.GetBoolean(),
            saved.GetRawText()
        );
        Assert.Equal(1, tasks.Creates);
        Assert.NotEqual("[]", records.Dump());
    }

    [Theory]
    [InlineData(null, "planning:read planning:write memory:read")]
    [InlineData(false, "planning:read planning:write memory:read")]
    [InlineData(true, "planning:read planning:write")]
    [InlineData(true, "planning:write")]
    public async Task OtherConnectionsWriteAsBefore(bool? confirmed, string permissions)
    {
        oauth.Confirmed = confirmed;
        Configure(permissions.Split(' '));
        var saved = await CreateTask();
        Assert.False(
            saved.TryGetProperty("isError", out var failed) && failed.GetBoolean(),
            saved.GetRawText()
        );
        Assert.Equal(1, tasks.Creates);
    }

    // Reads, the activity and the mailbox are no memory, so they need no read of it.
    [Fact]
    public async Task OnlyWritesToThePlannerAndTheMemoryNeedTheRead()
    {
        oauth.Confirmed = true;
        Configure([.. typeof(McpScopes).GetFields().Select(field => (string)field.GetValue(null)!)]);
        foreach (var name in new[] { "today_context", "tasks_list", "questions_list" })
        {
            await Tool(name, name == "today_context" ? new { zone = "UTC" } : new { });
            Assert.Equal((name, "succeeded"), (activity.Last.Action, activity.Last.Status));
        }
        await Tool(
            "messages_send",
            new
            {
                email = new
                {
                    to = new[] { "person@example.test" },
                    subject = "A subject",
                    body = "A body",
                },
                detail = "The user asked for this email.",
                idempotencyKey = "central-email",
            }
        );
        Assert.Equal(("messages_send", "succeeded"), (activity.Last.Action, activity.Last.Status));
    }
}
