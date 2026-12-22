using System.Text.Json;
using DayByDay.Api.Mcp;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Models.Security.Constants;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed partial class McpTransportTests
{
    private static object TaskWith(object? title, object? dueDate, object? priority = null) =>
        new
        {
            listId = "sample",
            title,
            description = "",
            dueDate,
            completed = false,
            priority,
        };

    public static TheoryData<string, object, string, string> MalformedArguments =>
        new()
        {
            { "task_create", new { detail = "x" }, "task", "This field is required." },
            { "task_create", new { task = "Pay", detail = "x" }, "task", "Send an object." },
            {
                "task_create",
                new { task = new { title = "T" }, detail = "x" },
                "task.listId",
                "This field is required."
            },
            { "task_create", new { task = TaskWith(5, null), detail = "x" }, "task.title", "Send text." },
            {
                "task_create",
                new { task = TaskWith(null, null), detail = "x" },
                "task.title",
                "Send a value. Null is not accepted here."
            },
            {
                "task_create",
                new { task = TaskWith("T", "31/12/2026"), detail = "x" },
                "task.dueDate",
                "Use a date as YYYY-MM-DD."
            },
            {
                "task_create",
                new { task = TaskWith("T", null, 1.5), detail = "x" },
                "task.priority",
                "Send a whole number."
            },
            {
                "task_create",
                new { task = new { listId = "l", colour = "red" }, detail = "x" },
                "task.colour",
                "The tool has no such field."
            },
            { "task_get", new { }, "id", "This field is required." },
            { "task_get", new { id = 5 }, "id", "Send text." },
            { "tasks_list", new { limit = "ten" }, "limit", "Send a whole number." },
            {
                "tasks_list",
                new { offset = (int?)null },
                "offset",
                "Send a value. Null is not accepted here."
            },
            { "task_occurrences", new { from = "2026-12-01" }, "to", "This field is required." },
            { "tasks_batch_update", new { items = new { id = "t" }, detail = "x" }, "items", "Send a list." },
            {
                "tasks_batch_update",
                new
                {
                    items = new object[]
                    {
                        new { id = "a", task = new { etag = "v1" } },
                        new { id = "b", task = new { etag = "v1", completed = "yes" } },
                    },
                    detail = "x",
                },
                "items[1].task.completed",
                "Send true or false."
            },
            {
                "tasks_batch_update",
                new { items = new object?[] { null }, detail = "x" },
                "items[0]",
                "Send a value. Null is not accepted here."
            },
            {
                "event_create",
                new
                {
                    @event = new
                    {
                        id = "826721c630dd44abb1d7268f1e056134",
                        title = "E",
                        description = "",
                        zone = "UTC",
                        startUtc = "22 December, 10:00",
                    },
                    detail = "x",
                },
                "event.startUtc",
                "Use an instant as YYYY-MM-DDTHH:MM:SSZ."
            },
            {
                "question_get",
                new { id = "826721c630dd44abb1d7268f1e056134" },
                "id",
                "Use a UUID with dashes."
            },
        };

    [Theory]
    [MemberData(nameof(MalformedArguments))]
    public async Task AMalformedArgumentNamesItsFieldAndItsRule(
        string tool,
        object arguments,
        string field,
        string reason
    )
    {
        Configure(
            McpScopes.PlanningRead,
            McpScopes.PlanningWrite,
            McpScopes.KnowledgeRead,
            McpScopes.KnowledgeWrite
        );
        Assert.Equal(reason, await Refused(tool, arguments, field));
        Assert.Equal(0, tasks.Creates);
        Assert.Equal(0, calendar.Creates);
        Assert.Empty(tasks.UpdateBatches);
        Assert.Empty(questions.Calls);
        Assert.Null(tasks.LastFilter);
    }

    [Fact]
    public async Task ValuesThatTheSchemaAllowsReachTheTool()
    {
        Configure(McpScopes.PlanningRead, McpScopes.PlanningWrite);
        // Null stands for an optional value that was left out, and a number can come as text.
        await Tool(
            "tasks_list",
            new
            {
                search = (string?)null,
                dueFrom = (string?)null,
                limit = "5",
                detail = (string?)null,
            }
        );
        Assert.Equal("succeeded", activity.Last.Status);
        Assert.Equal(new TaskQueryDto(Limit: 5), tasks.LastFilter);

        await Tool(
            "task_create",
            new
            {
                task = NewTask(),
                detail = "Create.",
                idempotencyKey = (string?)null,
            }
        );
        Assert.Equal(1, tasks.Creates);
    }

    // The SDK can publish a form that no tool uses yet. It must not turn a good call into a failure.
    [Theory]
    [InlineData("""{}""", """{"any":[1]}""")]
    [InlineData("""{"type":"object","additionalProperties":{"type":"string"}}""", """{"any":"value"}""")]
    [InlineData("""{"type":"array"}""", """[1,"two"]""")]
    public void AFormThatIsNotReadIsLeftToTheSdk(string schema, string value)
    {
        using var published = JsonDocument.Parse(schema);
        using var sent = JsonDocument.Parse(value);
        Assert.Null(McpArguments.Check(published.RootElement, sent.RootElement));
    }

    [Fact]
    public async Task ARejectionNeverLogsWhatTheCallerSent()
    {
        Configure(McpScopes.PlanningWrite);
        await Refused("task_create", new { task = NewTask(), detail = "password: sample-value" }, "detail");
        Assert.Equal("", activity.Last.Detail);
        await Refused(
            "task_create",
            new Dictionary<string, object>
            {
                [new string('n', 500)] = "Private value",
                ["detail"] = "Create.",
            },
            new string('n', 64)
        );
        var log = JsonSerializer.Serialize(activity.Entries);
        Assert.DoesNotContain("sample-value", log);
        Assert.DoesNotContain("nnn", log);
        Assert.DoesNotContain("Private value", log);
    }
}
