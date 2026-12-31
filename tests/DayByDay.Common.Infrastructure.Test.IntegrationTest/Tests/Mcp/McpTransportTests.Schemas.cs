using System.Text.Json;
using DayByDay.Models.Security.Constants;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed partial class McpTransportTests
{
    private async Task<JsonElement[]> AllTools()
    {
        Configure(
            McpScopes.PlanningRead,
            McpScopes.PlanningWrite,
            McpScopes.MemoryRead,
            McpScopes.MemoryWrite,
            McpScopes.ActivityRead,
            McpScopes.ActivityWrite,
            McpScopes.EmailRead,
            McpScopes.EmailSend,
            McpScopes.Reprocess,
            McpScopes.EmailWrite,
            McpScopes.SmsRead,
            McpScopes.SmsWrite,
            McpScopes.SmsSend
        );
        return (await Call("tools/list", new { })).GetProperty("tools").EnumerateArray().ToArray();
    }

    private static JsonElement At(JsonElement schema, string path)
    {
        foreach (var part in path.Split('.'))
        {
            var array = part.EndsWith("[]", StringComparison.Ordinal);
            schema = schema.GetProperty("properties").GetProperty(array ? part[..^2] : part);
            if (array)
            {
                schema = schema.GetProperty("items");
            }
        }
        return schema;
    }

    [Fact]
    public async Task EveryToolDeclaresAnOutputSchemaAndReturnsMatchingStructuredContent()
    {
        var tools = await AllTools();
        Assert.Equal(65, tools.Length);
        foreach (var tool in tools)
        {
            var name = tool.GetProperty("name").GetString();
            Assert.True(tool.TryGetProperty("outputSchema", out var output), name);
            Assert.Equal("object", output.GetProperty("type").GetString());
            Assert.True(output.GetProperty("properties").EnumerateObject().Any(), name);
        }

        // The text block stays what it was for existing clients. The structured block is additional.
        Configure("planning:write", "planning:read");
        var created = await Call(
            "tools/call",
            new
            {
                name = "task_create",
                arguments = new
                {
                    task = new
                    {
                        listId = "sample",
                        title = "t",
                        description = "",
                        dueDate = (string?)null,
                        completed = false,
                    },
                    detail = "Create a sample.",
                },
            }
        );
        Assert.Equal("created", created.GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Equal("created", created.GetProperty("structuredContent").GetProperty("result").GetString());
        var list = await Call("tools/call", new { name = "tasks_list", arguments = new { } });
        Assert.False(list.GetProperty("structuredContent").GetProperty("hasMore").GetBoolean());
    }

    [Fact]
    public async Task InputSchemasPublishTheRealLimits()
    {
        var tools = (await AllTools()).ToDictionary(tool => tool.GetProperty("name").GetString()!);
        JsonElement Input(string tool, string path) => At(tools[tool].GetProperty("inputSchema"), path);

        Assert.Equal(20, Input("messages_reprocess", "limit").GetProperty("maximum").GetInt32());
        Assert.Equal(20, Input("messages_reprocess", "messageIds").GetProperty("maxItems").GetInt32());
        Assert.Equal(20, Input("messages_reprocess", "remoteIds").GetProperty("maxItems").GetInt32());
        foreach (var (name, tool) in tools)
        {
            var properties = tool.GetProperty("inputSchema").GetProperty("properties");
            if (properties.TryGetProperty("detail", out var detail))
            {
                Assert.Equal(1, detail.GetProperty("minLength").GetInt32());
                Assert.Equal(2000, detail.GetProperty("maxLength").GetInt32());
            }
        }

        foreach (var tool in new[] { "task_create", "task_update" })
        {
            Assert.Equal(1, Input(tool, "task.title").GetProperty("minLength").GetInt32());
            Assert.Equal(1024, Input(tool, "task.title").GetProperty("maxLength").GetInt32());
            Assert.Equal(200_000, Input(tool, "task.description").GetProperty("maxLength").GetInt32());
        }
        Assert.Equal(
            200_000,
            Input("tasks_batch_update", "items[].task.description").GetProperty("maxLength").GetInt32()
        );
        Assert.Equal(100, Input("tasks_batch_update", "items").GetProperty("maxItems").GetInt32());
        Assert.Equal(1, Input("tasks_batch_create", "items").GetProperty("minItems").GetInt32());
        Assert.Equal(100, Input("tasks_list", "limit").GetProperty("maximum").GetInt32());
        Assert.Equal(100, Input("tasks_list", "search").GetProperty("maxLength").GetInt32());
        Assert.Equal(1024, Input("event_create", "event.title").GetProperty("maxLength").GetInt32());
        Assert.Equal(200_000, Input("event_update", "event.description").GetProperty("maxLength").GetInt32());
        Assert.Equal(500, Input("question_create", "entry.question").GetProperty("maxLength").GetInt32());
        Assert.Equal(8000, Input("question_update", "entry.answer").GetProperty("maxLength").GetInt32());
        Assert.Equal(
            12,
            Input("questions_batch_update", "items[].entry.tags").GetProperty("maxItems").GetInt32()
        );
        Assert.Equal(48, Input("question_create", "entry.tags[]").GetProperty("maxLength").GetInt32());
        Assert.Equal(250, Input("messages_send", "email.subject").GetProperty("maxLength").GetInt32());
        Assert.Equal(16_000, Input("messages_send", "email.body").GetProperty("maxLength").GetInt32());
        Assert.Equal(16_000, Input("messages_reply", "reply.text").GetProperty("maxLength").GetInt32());
        Assert.Equal(50, Input("messages_send", "email.to").GetProperty("maxItems").GetInt32());
        Assert.Equal(500, Input("messages_search", "query").GetProperty("maxLength").GetInt32());
        Assert.Equal(480, Input("messages_draft_create", "sms.text").GetProperty("maxLength").GetInt32());
        Assert.Equal(480, Input("messages_draft_update", "sms.text").GetProperty("maxLength").GetInt32());
        Assert.Equal(32, Input("messages_draft_create", "sms.number").GetProperty("maxLength").GetInt32());
        Assert.Equal(60, Input("messages_draft_create", "sms.name").GetProperty("maxLength").GetInt32());
        // The person is a participant or a number, so neither of them is required.
        Assert.Equal(
            ["itemKind", "itemId", "text"],
            Input("messages_draft_create", "sms")
                .GetProperty("required")
                .EnumerateArray()
                .Select(item => item.GetString())
        );
        Assert.Equal(32, Input("messages_reply", "reply.approval").GetProperty("maxLength").GetInt32());
        Assert.Equal(32, Input("messages_send", "approval").GetProperty("minLength").GetInt32());
        Assert.Equal(500, Input("messages_drafts_list", "query").GetProperty("maxLength").GetInt32());
        Assert.Equal(50, Input("messages_threads", "limit").GetProperty("maximum").GetInt32());
        // A text message is never sent or drafted twice by a repeated call, so its key is not optional.
        foreach (var tool in new[] { "messages_draft_create", "messages_send", "messages_reply" })
        {
            var required = tools[tool].GetProperty("inputSchema").GetProperty("required").EnumerateArray();
            Assert.Subset(
                required.Select(item => item.GetString()!).ToHashSet(),
                new HashSet<string> { "detail", "idempotencyKey" }
            );
        }
        foreach (
            var (tool, path) in new[]
            {
                ("task_create", "task."),
                ("tasks_batch_create", "items[].task."),
                ("event_create", "event."),
            }
        )
        {
            Assert.Equal(16, Input(tool, path + "provider").GetProperty("maxLength").GetInt32());
            Assert.Equal(256, Input(tool, path + "externalId").GetProperty("maxLength").GetInt32());
            Assert.Equal(128, Input(tool, "idempotencyKey").GetProperty("maxLength").GetInt32());
        }
        foreach (var tool in new[] { "tasks_batch_delete", "events_batch_delete" })
        {
            Assert.Equal(100, Input(tool, "items").GetProperty("maxItems").GetInt32());
            Assert.Equal(1, Input(tool, "items[].id").GetProperty("minLength").GetInt32());
        }
    }

    [Fact]
    public async Task TheTaskListOutputSchemaAllowsFullTasksAndSummaries()
    {
        var tools = await AllTools();
        var output = tools
            .Single(tool => tool.GetProperty("name").GetString() == "tasks_list")
            .GetProperty("outputSchema");
        var variants = At(output, "tasks")
            .GetProperty("items")
            .GetProperty("anyOf")
            .EnumerateArray()
            .ToArray();
        Assert.Equal(2, variants.Length);
        Assert.True(variants[0].GetProperty("properties").TryGetProperty("description", out _));
        Assert.False(variants[1].GetProperty("properties").TryGetProperty("description", out _));
        Assert.True(variants[1].GetProperty("properties").TryGetProperty("descriptionExcerpt", out _));
    }
}
