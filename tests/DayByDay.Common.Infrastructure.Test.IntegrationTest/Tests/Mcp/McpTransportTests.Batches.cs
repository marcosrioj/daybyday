using System.Text.Json;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed partial class McpTransportTests
{
    private static JsonElement Text(JsonElement result) =>
        JsonSerializer.Deserialize<JsonElement>(
            result.GetProperty("content")[0].GetProperty("text").GetString()!
        );

    [Fact]
    public async Task ABatchOfOneHundredTaskUpdatesIsOneRequestOneLogEntryAndOnePartialFailure()
    {
        Configure("planning:write");
        var items = Enumerable
            .Range(0, 100)
            .Select(index => new
            {
                id = "task-" + index,
                task = new
                {
                    etag = index == 41 ? "stale" : "v" + index,
                    listId = "sample",
                    title = "Title " + index,
                    // About 1 KiB each: the whole body is far above the 64 KiB limit of a single call.
                    description = new string('d', 1000),
                    dueDate = (string?)null,
                    completed = false,
                },
            })
            .ToArray();
        await Call("tools/call", new { name = "tasks_batch_update", arguments = new { items } }, 422);
        Assert.Equal("invalid_detail", activity.Last.Outcome);
        var before = activity.Entries.Count;

        var reply = await Call(
            "tools/call",
            new
            {
                name = "tasks_batch_update",
                arguments = new { items, detail = "Reformat the sample tasks." },
            }
        );

        Assert.Equal(before + 1, activity.Entries.Count);
        Assert.Equal("succeeded", activity.Last.Status);
        Assert.Equal("Batch of 100: 99 succeeded, 1 failed.", activity.Last.Outcome);
        Assert.Equal("Reformat the sample tasks.", activity.Last.Detail);
        Assert.DoesNotContain("Title", JsonSerializer.Serialize(activity.Last));
        var body = Text(reply);
        Assert.Equal(99, body.GetProperty("succeeded").GetInt32());
        Assert.Equal(1, body.GetProperty("failed").GetInt32());
        var results = body.GetProperty("results").EnumerateArray().ToArray();
        Assert.Equal(100, results.Length);
        Assert.Equal(
            Enumerable.Range(0, 100).Select(index => "task-" + index),
            results.Select(r => r.GetProperty("id").GetString())
        );
        Assert.Equal("v0-new", results[0].GetProperty("etag").GetString());
        Assert.True(results[0].GetProperty("ok").GetBoolean());
        var failed = results[41];
        Assert.False(failed.GetProperty("ok").GetBoolean());
        Assert.Equal("ETAG_CONFLICT", failed.GetProperty("error").GetProperty("code").GetString());
        Assert.Single(tasks.UpdateBatches);
        Assert.Equal(100, tasks.UpdateBatches[0].Length);
    }

    [Fact]
    public async Task BatchesReachTheServicesForCreatesAndQuestions()
    {
        Configure("planning:write", "knowledge:write");
        var created = await Call(
            "tools/call",
            new
            {
                name = "tasks_batch_create",
                arguments = new
                {
                    items = new[]
                    {
                        new
                        {
                            task = new
                            {
                                listId = "sample",
                                title = "A",
                                description = "",
                                dueDate = (string?)null,
                                completed = false,
                            },
                        },
                    },
                    detail = "Create sample tasks.",
                },
            }
        );
        Assert.Equal("new-0", Text(created).GetProperty("results")[0].GetProperty("id").GetString());
        Assert.Equal("Google tasks batch", activity.Last.Target);

        var id = Guid.NewGuid();
        var update = await Call(
            "tools/call",
            new
            {
                name = "questions_batch_update",
                arguments = new
                {
                    items = new[]
                    {
                        new
                        {
                            id,
                            entry = new
                            {
                                question = "Q?",
                                answer = "A",
                                tags = Array.Empty<string>(),
                                version = 3,
                            },
                        },
                        new
                        {
                            id,
                            entry = new
                            {
                                question = "Q?",
                                answer = "A",
                                tags = Array.Empty<string>(),
                                version = 0,
                            },
                        },
                    },
                    detail = "Reformat answers.",
                },
            }
        );
        var results = Text(update).GetProperty("results").EnumerateArray().ToArray();
        Assert.Equal(4, results[0].GetProperty("version").GetInt32());
        Assert.Equal("VERSION_CONFLICT", results[1].GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("Batch of 2: 1 succeeded, 1 failed.", activity.Last.Outcome);

        var create = await Call(
            "tools/call",
            new
            {
                name = "questions_batch_create",
                arguments = new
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
                    detail = "Save sample questions.",
                },
            }
        );
        Assert.Equal(1, Text(create).GetProperty("results")[0].GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task BatchToolsRequireTheirWriteScopeAndDocumentTheRateLimit()
    {
        Configure("planning:read", "knowledge:read");
        var hidden = (await Call("tools/list", new { }))
            .GetProperty("tools")
            .EnumerateArray()
            .Select(t => t.GetProperty("name").GetString());
        Assert.DoesNotContain("tasks_batch_update", hidden);
        await Call("tools/call", new { name = "questions_batch_update", arguments = new { } }, 403);

        Configure("planning:write", "knowledge:write");
        var tools = (await Call("tools/list", new { })).GetProperty("tools").EnumerateArray().ToArray();
        foreach (
            var name in new[]
            {
                "tasks_batch_create",
                "tasks_batch_update",
                "questions_batch_create",
                "questions_batch_update",
            }
        )
        {
            var tool = tools.Single(entry => entry.GetProperty("name").GetString() == name);
            var description = tool.GetProperty("description").GetString()!;
            Assert.Contains("60 MCP requests per minute", description);
            Assert.Contains("counts as one request", description);
            Assert.Contains("Retry-After", description);
            Assert.Contains("RATE_LIMITED", description);
            Assert.Contains("up to 100", description);
            var input = tool.GetProperty("inputSchema");
            Assert.Contains(
                "detail",
                input.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            );
            Assert.Contains(
                "items",
                input.GetProperty("required").EnumerateArray().Select(item => item.GetString())
            );
        }
    }
}
