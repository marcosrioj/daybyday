using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

// What an assistant changes must be in the activity of the record it changed. The tools, the planner and the activity
// log are the real ones, because each of them was right by itself while the page of a task stayed empty.
[Collection("planning")]
public sealed class McpActivityTests(PlanningDatabase database) : IAsyncLifetime
{
    private const string Detail = "Synthetic request.";
    private readonly HttpClient http = new(new SocketsHttpHandler { UseProxy = false });
    private readonly FakeOAuth oauth = new();
    private WebApplication? app;

    public async Task InitializeAsync()
    {
        if (database.Source == null)
        {
            return;
        }
        PlanningDatabase.AddUser(database.Source, oauth.User);
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(database.Source);
        builder.Services.AddScoped<RequestCorrelation>();
        builder.Services.AddSingleton<IObjectStore>(new MemoryObjectStore());
        builder.Services.AddActivityBusiness();
        builder.Services.AddSessionBusiness();
        builder.Services.AddSingleton<IOAuthService>(oauth);
        builder.Services.AddSingleton<IMcpAccessService>(new FakeMcpAccess());
        builder.Services.AddSingleton<IPlanningCredentials>(new FakePlanningCredentials(null));
        builder.Services.AddTaskItemBusiness();
        builder.Services.AddQuestionBusiness();
        builder.Services.AddScoped<IAttachmentOwners, QuestionAttachmentOwners>();
        builder.Services.AddScoped<IQuestionHistorySource, QuestionHistorySource>();
        builder.Services.AddDayByDayMcp();
        app = builder.Build();
        app.UseMiddleware<ApiErrorHandlingMiddleware>();
        app.MapMcpFor(oauth.User);
        await app.StartAsync();
        http.BaseAddress = new Uri(app.Urls.Single());
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            oauth.Issue(
                McpScopes.PlanningRead,
                McpScopes.PlanningWrite,
                McpScopes.KnowledgeRead,
                McpScopes.KnowledgeWrite
            )
        );
    }

    public async Task DisposeAsync()
    {
        http.Dispose();
        if (app != null)
        {
            await app.DisposeAsync();
        }
    }

    private async Task<JsonElement> Call(string name, object arguments)
    {
        using var response = await http.PostAsJsonAsync(
            McpAccess.Path,
            new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "tools/call",
                @params = new { name, arguments },
            }
        );
        var body = await response.Content.ReadAsStringAsync();
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
        {
            body = body.Split('\n').First(line => line.StartsWith("data:", StringComparison.Ordinal))[5..];
        }
        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("result");
    }

    private async Task<JsonElement> Tool(string name, object arguments)
    {
        var result = await Call(name, arguments);
        Assert.False(
            result.TryGetProperty("isError", out var error) && error.GetBoolean(),
            result.ToString()
        );
        return result.TryGetProperty("structuredContent", out var data) ? data : default;
    }

    private async Task<string> Created(string name, object arguments) =>
        (await Tool(name, arguments)).GetProperty("result").GetString()!;

    private Task<string> NewTask(string title, string list = "@default", object? more = null) =>
        Created("task_create", new { task = With(more, NewTaskFields(title, list)), detail = Detail });

    private static Dictionary<string, object?> NewTaskFields(string title, string list = "@default") =>
        new()
        {
            ["listId"] = list,
            ["title"] = title,
            ["description"] = "",
            ["dueDate"] = null,
            ["completed"] = false,
        };

    private Task<string> NewEvent(string title, object? more = null) =>
        Created(
            "event_create",
            new
            {
                @event = With(
                    more,
                    new()
                    {
                        ["id"] = Guid.NewGuid().ToString("N"),
                        ["title"] = title,
                        ["description"] = "",
                        ["zone"] = "UTC",
                        ["startUtc"] = "2026-12-22T15:00:00Z",
                        ["endUtc"] = "2026-12-22T16:00:00Z",
                    }
                ),
                detail = Detail,
            }
        );

    private static Dictionary<string, object?> With(object? more, Dictionary<string, object?> fields)
    {
        foreach (var property in more?.GetType().GetProperties() ?? [])
        {
            fields[property.Name] = property.GetValue(more);
        }
        return fields;
    }

    private static object Entry(string question, string answer, int? version = null)
    {
        var fields = new Dictionary<string, object?>
        {
            ["question"] = question,
            ["answer"] = answer,
            ["tags"] = Array.Empty<string>(),
        };
        if (version != null)
        {
            fields["version"] = version;
        }
        return fields;
    }

    private Task<JsonElement> Get(string id) => Tool("task_get", new { id });

    private async Task<JsonElement[]> Events() =>
        [
            .. (
                await Tool(
                    "events_list",
                    new
                    {
                        from = "2026-12-22",
                        to = "2026-12-25",
                        zone = "UTC",
                    }
                )
            )
                .GetProperty("events")
                .EnumerateArray(),
        ];

    private async Task<T> With<T>(Func<IServiceProvider, Task<T>> work)
    {
        using var scope = app!.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<DayByDay.Security.Business.Session.Users.ActingUser>().Id =
            oauth.User;
        return await work(scope.ServiceProvider);
    }

    // The activity a person sees on the page of a record, newest first.
    private Task<ActivityDto[]> ActivityOf(string target) =>
        With(async services =>
            (
                await services
                    .GetRequiredService<IActivityService>()
                    .List(0, 100, null, null, null, null, default, target: target)
            ).Items
        );

    private async Task<string> TaskTarget(string id) =>
        $"list={(await Get(id)).GetProperty("listId").GetString()} task={id}";

    private async Task<ActivityDto[]> OfTask(string id) => await ActivityOf(await TaskTarget(id));

    private Task<ActivityDto[]> OfEvent(string id) => ActivityOf("primary event=" + id);

    private Task<ActivityDto[]> OfQuestion(string id) => ActivityOf("question=" + id);

    private Task<ActivityChangeDto[]> Changes(ActivityDto entry) =>
        With(async services =>
            (
                await services
                    .GetRequiredService<IActivityService>()
                    .List(0, 10, null, null, null, entry.Id, default, includeChanges: true)
            )
                .Items.Single(item => item.Id == entry.Id)
                .Changes
            ?? []
        );

    private static string[] Actions(ActivityDto[] entries) => [.. entries.Select(entry => entry.Action)];

    [PlanningFact]
    public async Task AnUpdateThatSendsOnlyWhatChangedIsInTheActivityOfItsTask()
    {
        var id = await NewTask("Draft");
        await Tool(
            "task_update",
            new
            {
                id,
                task = new { etag = "v1", title = "Final" },
                detail = "The report has a new name.",
            }
        );
        var entries = await OfTask(id);
        Assert.Equal(["task_update", "task_create"], Actions(entries));
        var update = entries[0];
        Assert.Equal(
            ("mcp", "Muse", "succeeded", "The report has a new name.", await TaskTarget(id)),
            (update.Source, update.Agent, update.Status, update.Detail, update.Target)
        );
        Assert.Equal([new("Title", "Draft", "Final")], await Changes(update));

        // Reading the task is not part of what happened to it.
        await Get(id);
        await Tool("task_items_list", new { taskId = id });
        Assert.Equal(2, (await OfTask(id)).Length);

        await Tool(
            "task_completion",
            new
            {
                id,
                completion = new
                {
                    etag = "v2",
                    listId = "@default",
                    dueDate = (string?)null,
                    completed = true,
                },
                detail = Detail,
            }
        );
        Assert.Equal("task_completion", (await OfTask(id))[0].Action);
    }

    [PlanningFact]
    public async Task ACallThatFailedIsInTheActivityOfTheTaskItNamed()
    {
        var id = await NewTask("Draft");
        var refused = await Call(
            "task_update",
            new
            {
                id,
                task = new { etag = "v9", title = "Final" },
                detail = Detail,
            }
        );
        Assert.True(refused.GetProperty("isError").GetBoolean());
        var failed = (await OfTask(id))[0];
        Assert.Equal(("task_update", "failed", $"task={id}"), (failed.Action, failed.Status, failed.Target));
    }

    [PlanningFact]
    public async Task EveryTaskOfABatchKeepsItsOwnActivity()
    {
        var made = await Tool(
            "tasks_batch_create",
            new
            {
                items = new[] { new { task = NewTaskFields("Alpha") }, new { task = NewTaskFields("Beta") } },
                detail = Detail,
            }
        );
        var ids = made.GetProperty("results")
            .EnumerateArray()
            .Select(item => item.GetProperty("id").GetString()!)
            .ToArray();
        await Tool(
            "tasks_batch_update",
            new
            {
                items = new object[]
                {
                    new { id = ids[0], task = new { etag = "v1", title = "Alpha 2" } },
                    new { id = ids[1], task = new { etag = "v1", priority = 2 } },
                },
                detail = "Plan the week.",
            }
        );
        var first = await OfTask(ids[0]);
        var second = await OfTask(ids[1]);
        Assert.Equal(["task_update", "task_create"], Actions(first));
        Assert.Equal(["task_update", "task_create"], Actions(second));
        Assert.Equal([new("Title", "Alpha", "Alpha 2")], await Changes(first[0]));
        Assert.Equal([new("Priority", null, "2")], await Changes(second[0]));
        Assert.All([first[0], second[0]], entry =>
            Assert.Equal(
                ("mcp", "Muse", "succeeded", "Plan the week.", "1 field changed."),
                (entry.Source, entry.Agent, entry.Status, entry.Detail, entry.Outcome)
            )
        );
        // The call itself stays one entry that says how many records it changed.
        var batch = Assert.Single(await ActivityOf("tasks batch"), item =>
            item.Action == "tasks_batch_update"
        );
        Assert.Equal([new("Batch", null, "2 changes")], await Changes(batch));

        // A batch with one task that is refused still keeps what it did to the other.
        var target = await TaskTarget(ids[0]);
        await Tool(
            "tasks_batch_delete",
            new
            {
                items = new object[]
                {
                    new
                    {
                        id = ids[0],
                        listId = "@default",
                        etag = "v2",
                    },
                    new
                    {
                        id = ids[1],
                        listId = "@default",
                        etag = "v9",
                    },
                },
                detail = Detail,
            }
        );
        Assert.Equal("task_delete", (await ActivityOf(target))[0].Action);
        Assert.Equal(2, (await OfTask(ids[1])).Length);
    }

    [PlanningFact]
    public async Task StepsFilesAndUndoAreInTheActivityOfTheTask()
    {
        var id = await NewTask("Pack");
        var step = await Created(
            "task_item_create",
            new
            {
                taskId = id,
                item = new { text = "Tent" },
                detail = Detail,
            }
        );
        await Tool(
            "task_items_batch_upsert",
            new
            {
                taskId = id,
                items = new[] { new { key = "a", text = "Stove" }, new { key = "b", text = "Map" } },
                detail = Detail,
            }
        );
        await Tool(
            "task_item_delete",
            new
            {
                taskId = id,
                itemId = step,
                detail = Detail,
            }
        );
        var file = await Created(
            "attachment_add",
            new
            {
                kind = "task",
                ownerId = id,
                file = new
                {
                    fileName = "plan.txt",
                    contentType = "text/plain",
                    text = "Plan",
                },
                detail = Detail,
            }
        );
        await Tool("attachment_delete", new { id = file, detail = Detail });
        await Tool("undo_last", new { detail = Detail });
        var entries = await OfTask(id);
        Assert.Equal(
            [
                "undo_last",
                "attachment_delete",
                "attachment_add",
                "task_item_delete",
                "task_items_batch_upsert",
                "task_item_create",
                "task_create",
            ],
            Actions(entries)
        );
        Assert.All(entries, entry => Assert.True(entry.HasChanges));
    }

    [PlanningFact]
    public async Task AnUndoneBatchIsInTheActivityOfEachTask()
    {
        var ids = new[] { await NewTask("Alpha"), await NewTask("Beta") };
        await Tool(
            "tasks_batch_update",
            new
            {
                items = ids.Select(id => new { id, task = new { etag = "v1", priority = 1 } }),
                detail = Detail,
            }
        );
        await Tool("undo_last", new { detail = Detail });
        foreach (var id in ids)
        {
            var entries = await OfTask(id);
            Assert.Equal(["undo_last", "task_update", "task_create"], Actions(entries));
            Assert.Equal([new("Undone", null, "2 changes in 2 records")], await Changes(entries[0]));
        }
    }

    [PlanningFact]
    public async Task ATaskThatChangesListKeepsItsActivityAndSaysWhereItWent()
    {
        var id = await NewTask("Paint the fence");
        var child = await NewTask("Buy the paint", more: new { parentId = id });
        var garden = await Created("task_list_create", new { title = "Garden", detail = Detail });
        await Tool(
            "task_update",
            new
            {
                id,
                task = new { etag = "v1", listId = garden },
                detail = Detail,
            }
        );
        foreach (var moved in new[] { id, child })
        {
            var entries = await OfTask(moved);
            Assert.StartsWith($"list={garden} ", entries[0].Target);
            Assert.Equal(["task_update", "task_create"], Actions(entries));
            Assert.Equal([new("List", "My Tasks", "Garden")], await Changes(entries[0]));
        }

        await Tool(
            "task_update",
            new
            {
                id,
                task = new { etag = "v2", reminders = new[] { new { atUtc = "2026-12-24T14:30:00Z" } } },
                detail = Detail,
            }
        );
        Assert.Equal(
            [new("Reminders", null, "2026-12-24 14:30:00 UTC")],
            await Changes((await OfTask(id))[0])
        );

        // Deleting the list moves the tasks it still has, which is a change of theirs too.
        var home = await Created("task_list_create", new { title = "Home", detail = Detail });
        await Tool(
            "task_list_delete",
            new
            {
                id = garden,
                moveToListId = home,
                detail = Detail,
            }
        );
        foreach (var moved in new[] { id, child })
        {
            Assert.Equal(
                [new("List", "Garden", "Home")],
                await Changes((await OfTask(moved)).First(entry => entry.Action == "task_update"))
            );
        }
        var target = await TaskTarget(child);
        await Tool(
            "task_list_delete",
            new
            {
                id = home,
                deleteTasks = true,
                detail = Detail,
            }
        );
        Assert.Equal("task_delete", (await ActivityOf(target))[0].Action);
        Assert.Contains("task_list_delete", Actions(await ActivityOf($"list={home}")));
    }

    [PlanningFact]
    public async Task DeletingATaskIsInTheActivityOfItsSubtasks()
    {
        var id = await NewTask("Paint the fence");
        var child = await TaskTarget(await NewTask("Buy the paint", more: new { parentId = id }));
        await Tool(
            "task_delete",
            new
            {
                id,
                listId = "@default",
                etag = "v1",
                detail = Detail,
            }
        );
        Assert.Equal(["task_delete", "task_create"], Actions(await ActivityOf(child)));
    }

    [PlanningFact]
    public async Task TheNextTaskOfARepeatingOneSaysWhereItCameFrom()
    {
        var id = await NewTask(
            "Water the plants",
            more: new { dueDate = "2026-12-22", recurrence = "FREQ=DAILY" }
        );
        await Tool(
            "task_completion",
            new
            {
                id,
                completion = new
                {
                    etag = "v1",
                    listId = "@default",
                    dueDate = "2026-12-22",
                    completed = true,
                },
                detail = Detail,
            }
        );
        Assert.Equal(["task_completion", "task_create"], Actions(await OfTask(id)));
        var open = (await Tool("tasks_list", new { }))
            .GetProperty("tasks")
            .EnumerateArray()
            .Single(task => !task.GetProperty("completed").GetBoolean());
        var next = Assert.Single(await OfTask(open.GetProperty("id").GetString()!));
        // It is not a task that somebody just added, so it has an action of its own.
        Assert.Equal(("task_repeat", "Next task created."), (next.Action, next.Outcome));
        Assert.Equal([new("Scheduled date", "2026-12-22", "2026-12-23")], await Changes(next));

        // An update that only completes the task is the one entry of that call too.
        id = open.GetProperty("id").GetString()!;
        await Tool(
            "task_update",
            new
            {
                id,
                task = new { etag = "v1", completed = true },
                detail = Detail,
            }
        );
        var entries = await OfTask(id);
        Assert.Equal(["task_update", "task_repeat"], Actions(entries));
        Assert.Equal([new("Status", "Open", "Completed")], await Changes(entries[0]));
    }

    [PlanningFact]
    public async Task EveryChangeToAnEventIsInItsActivity()
    {
        var id = await NewEvent("Interview");
        string[] expected = ["event_create"];
        async Task Changed(string action, ActivityChangeDto change)
        {
            var entries = await OfEvent(id);
            expected = [action, .. expected];
            Assert.Equal(expected, Actions(entries));
            Assert.Equal([change], await Changes(entries[0]));
        }
        async Task Update(string etag, object fields) =>
            await Tool(
                "event_update",
                new { @event = With(fields, new() { ["id"] = id, ["etag"] = etag }), detail = Detail }
            );
        await Update("v1", new { colorId = "5" });
        await Changed("event_update", new("Colour", null, "5"));
        await Update("v2", new { reminders = new[] { new { method = "popup", minutes = 10 } } });
        await Changed("event_update", new("Reminders", "default", "popup 10 min before"));
        await Update("v3", new { attendees = new[] { new { email = "ana@example.test" } } });
        await Changed("event_update", new("Attendees", null, "1"));
        // The log counts guests and never lists their addresses, and a different guest is still a change.
        await Update("v4", new { attendees = new[] { new { email = "leo@example.test" } } });
        await Changed("event_update", new("Attendees", "1", "1 (list changed)"));
        await Tool(
            "attachment_add",
            new
            {
                kind = "event",
                ownerId = id,
                file = new
                {
                    fileName = "plan.txt",
                    contentType = "text/plain",
                    text = "Plan",
                },
                detail = Detail,
            }
        );
        await Changed("attachment_add", new("Attachment", null, "plan.txt (4 bytes)"));
        await Tool(
            "event_completion",
            new
            {
                id,
                completion = new { etag = "v5", completed = true },
                detail = Detail,
            }
        );
        await Changed("event_completion", new("Status", "Open", "Completed"));
        await Tool("undo_last", new { kind = "event", detail = Detail });
        await Changed("undo_last", new("Undone", null, "1 change"));

        var other = await NewEvent(
            "Lunch",
            new { startUtc = "2026-12-22T17:00:00Z", endUtc = "2026-12-22T18:00:00Z" }
        );
        await Tool(
            "events_batch_delete",
            new
            {
                items = (await Events()).Select(item => new
                {
                    id = item.GetProperty("id").GetString(),
                    etag = item.GetProperty("etag").GetString(),
                }),
                detail = Detail,
            }
        );
        Assert.Equal("event_delete", (await OfEvent(id))[0].Action);
        Assert.Equal(["event_delete", "event_create"], Actions(await OfEvent(other)));
    }

    [PlanningFact]
    public async Task AChangeToAWholeSeriesIsInTheActivityOfEachDate()
    {
        var series = await NewEvent("Standup", new { recurrence = "daily", recurrenceCount = 3 });
        var dates = (await Events()).Select(item => item.GetProperty("id").GetString()!).ToArray();
        Assert.Equal(3, dates.Length);
        async Task<string?> Etag(string id) =>
            (await Events())
                .Single(item => item.GetProperty("id").GetString() == id)
                .GetProperty("etag")
                .GetString();
        await Tool(
            "event_update",
            new
            {
                @event = new
                {
                    id = dates[0],
                    etag = await Etag(dates[0]),
                    scope = "series",
                    title = "Daily standup",
                },
                detail = Detail,
            }
        );
        await Tool(
            "event_completion",
            new
            {
                id = dates[1],
                completion = new { etag = await Etag(dates[1]), completed = true },
                detail = Detail,
            }
        );
        Assert.Equal(["event_update", "event_create"], Actions(await OfEvent(dates[0])));
        Assert.Equal(["event_completion", "event_update", "event_create"], Actions(await OfEvent(dates[1])));
        Assert.Equal(["event_update", "event_create"], Actions(await OfEvent(series)));
    }

    [PlanningFact]
    public async Task EveryChangeToAQuestionIsInItsActivity()
    {
        var made = await Tool(
            "questions_batch_create",
            new
            {
                items = new[]
                {
                    new { entry = Entry("When should I call?", "Mornings") },
                    new { entry = Entry("Where do I park?", "North lot") },
                },
                detail = Detail,
            }
        );
        var ids = made.GetProperty("results")
            .EnumerateArray()
            .Select(item => item.GetProperty("id").GetString()!)
            .ToArray();
        await Tool(
            "questions_batch_update",
            new
            {
                items = new[]
                {
                    new { id = ids[0], entry = Entry("When should I call?", "Ask first", 1) },
                    new { id = ids[1], entry = Entry("Where do I park?", "Ask first", 1) },
                },
                detail = Detail,
            }
        );
        await Tool("undo_last", new { kind = "question", detail = Detail });
        await Tool(
            "attachment_add",
            new
            {
                kind = "question",
                ownerId = ids[0],
                file = new
                {
                    fileName = "map.txt",
                    contentType = "text/plain",
                    text = "Map",
                },
                detail = Detail,
            }
        );
        Assert.Equal(
            ["attachment_add", "undo_last", "question_update", "question_create"],
            Actions(await OfQuestion(ids[0]))
        );
        var second = await OfQuestion(ids[1]);
        Assert.Equal(["undo_last", "question_update", "question_create"], Actions(second));
        Assert.Equal([new("Answer", "North lot", "Ask first")], await Changes(second[1]));
    }

    [PlanningFact]
    public async Task UpdatesSavedBeforeTheListWasKeptAreInTheActivityOfTheirTask()
    {
        var id = await NewTask("Draft");
        await With(async services =>
        {
            await using var db = PlanningDatabase.SecurityContext(database.Source!);
            db.UserScope = oauth.User;
            var key = await services.GetRequiredService<IUserKeys>().Get(oauth.User, default);
            foreach (
                var (action, target, changes) in new (string, string, string?)[]
                {
                    ("task_update", $"list= task={id}", """[{"field":"Title","before":"A","after":"B"}]"""),
                    ("task_get", $"task={id}", null),
                    (
                        "task_update",
                        $"list= task={Guid.NewGuid():D}",
                        """[{"field":"Title","before":"A","after":"B"}]"""
                    ),
                }
            )
            {
                var entry = new ActivityEntry
                {
                    Id = Guid.NewGuid(),
                    UserId = oauth.User,
                    Source = "mcp",
                    Agent = "Muse",
                    Action = action,
                    Status = "succeeded",
                    Target = target,
                    Detail = Detail,
                    Outcome = "Completed.",
                    ChangesJson = changes,
                    StartedUtc = DateTimeOffset.UtcNow,
                    FinishedUtc = DateTimeOffset.UtcNow,
                };
                key.Seal(entry);
                db.Activity.Add(entry);
            }
            return await db.SaveChangesAsync();
        });
        var entries = await OfTask(id);
        Assert.Equal(["task_update", "task_create"], Actions(entries));
        // A note on an entry is shown with it.
        await With(services =>
            services
                .GetRequiredService<IActivityService>()
                .Append(new(entries[0].Id, "Checked."), null, default)
        );
        Assert.Equal(["activity_append", "task_update", "task_create"], Actions(await OfTask(id)));
    }
}
