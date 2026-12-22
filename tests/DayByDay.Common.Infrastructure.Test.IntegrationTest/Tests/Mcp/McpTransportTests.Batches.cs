using System.Text.Json;
using DayByDay.Models.Planning.Dtos.TaskItem;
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
        await Refused("tasks_batch_update", new { items }, "detail");
        Assert.Empty(tasks.UpdateBatches);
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
        Assert.Equal("tasks batch", activity.Last.Target);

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
    public async Task BatchToolsRequireTheirWriteScopeADetailAndTheirItems()
    {
        string[] batches =
        [
            "events_batch_delete",
            "questions_batch_create",
            "questions_batch_update",
            "task_items_batch_upsert",
            "tasks_batch_create",
            "tasks_batch_delete",
            "tasks_batch_update",
        ];
        Configure("planning:read", "knowledge:read");
        var hidden = (await Call("tools/list", new { }))
            .GetProperty("tools")
            .EnumerateArray()
            .Select(tool => tool.GetProperty("name").GetString());
        Assert.Empty(batches.Intersect(hidden));
        foreach (var name in batches)
        {
            await Tool(name, new { }, 403);
        }

        Configure("planning:write", "knowledge:write");
        var tools = (await Call("tools/list", new { })).GetProperty("tools").EnumerateArray().ToArray();
        foreach (var name in batches)
        {
            var required = tools
                .Single(tool => tool.GetProperty("name").GetString() == name)
                .GetProperty("inputSchema")
                .GetProperty("required")
                .EnumerateArray()
                .Select(item => item.GetString())
                .ToArray();
            Assert.Contains("detail", required);
            Assert.Contains("items", required);
        }
    }

    [Fact]
    public async Task ABatchDeleteIsOneRequestAndOneLogEntryThatNamesNoRecord()
    {
        Configure("planning:write");
        const string detail = "The user asked to remove the repeated copies.";
        var before = activity.Entries.Count;
        await Refused(
            "tasks_batch_delete",
            new { items = new object[] { new { id = "t1", etag = "v1" } }, detail },
            "items[0].listId"
        );
        await Refused(
            "events_batch_delete",
            new { items = new object[] { new { id = "e1", etag = "v1" }, new { id = "e2" } }, detail },
            "items[1].etag"
        );
        Assert.Empty(tasks.DeleteBatches);
        Assert.Empty(calendar.DeleteBatches);

        var removed = await Tool(
            "tasks_batch_delete",
            new
            {
                items = new[]
                {
                    new
                    {
                        id = "t1",
                        listId = "l",
                        etag = "v1",
                    },
                    new
                    {
                        id = "t2",
                        listId = "l",
                        etag = "v3",
                    },
                },
                detail,
            }
        );
        Assert.Equal(
            ("tasks batch", "Batch of 2: 2 succeeded, 0 failed.", detail),
            (activity.Last.Target, activity.Last.Outcome, activity.Last.Detail)
        );
        Assert.Equal(2, Text(removed).GetProperty("succeeded").GetInt32());
        Assert.Equal(["t1", "t2"], Assert.Single(tasks.DeleteBatches).Select(item => item.Id));

        // One stale event fails alone and says why, and the others are deleted.
        var events = await Tool(
            "events_batch_delete",
            new
            {
                items = new[] { new { id = "e1", etag = "stale" }, new { id = "e2", etag = "v2" } },
                detail,
            }
        );
        Assert.Equal(
            ("events batch", "Batch of 2: 1 succeeded, 1 failed."),
            (activity.Last.Target, activity.Last.Outcome)
        );
        var results = Text(events).GetProperty("results").EnumerateArray().ToArray();
        Assert.Equal("ETAG_CONFLICT", results[0].GetProperty("error").GetProperty("code").GetString());
        Assert.True(results[1].GetProperty("ok").GetBoolean());
        Assert.Equal(before + 4, activity.Entries.Count);
    }
}
