using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

// The planner tools over the real planning services and a real database, through the MCP transport.
[Collection("planning")]
public sealed class McpPlannerTests : IAsyncLifetime
{
    private readonly PlanningDatabase database;
    private readonly HttpClient http = new(new SocketsHttpHandler { UseProxy = false });
    private readonly FakeOAuth oauth = new();
    private readonly Recorder activity = new();
    private WebApplication? app;

    public McpPlannerTests(PlanningDatabase database) => this.database = database;

    public async Task InitializeAsync()
    {
        if (database.Source == null)
        {
            return;
        }
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 64 * 1024);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IOAuthService>(oauth);
        builder.Services.AddSingleton<IMcpAccessService>(new FakeMcpAccess());
        builder.Services.AddSingleton<IEncryptionService>(new FakeEncryption());
        builder.Services.AddSingleton<IMcpIdempotencyService>(new MemoryIdempotency(TimeProvider.System));
        builder.Services.AddScoped<RequestCorrelation>();
        builder.Services.AddSingleton<IActivityService>(activity);
        builder.Services.AddSingleton(database.Source);
        builder.Services.AddSingleton<DayByDay.Planning.Business.TaskItem.Abstractions.IPlanningCredentials>(
            new FakePlanningCredentials(null)
        );
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ActingUser>();
        builder.Services.AddScoped<ICurrentUser, RequestUser>();
        builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        builder.Services.AddSingleton<IUserKeys>(TestKeys.Encrypted);
        builder.Services.AddSingleton<DayByDay.Common.Infrastructure.Telemetry.IChangeLog, QuietLog>();
        builder.Services.AddSingleton<IObjectStore>(new MemoryObjectStore());
        builder.Services.AddTaskItemBusiness();
        builder.Services.AddQuestionBusiness();
        builder.Services.AddScoped<
            DayByDay.Planning.Business.TaskItem.Abstractions.IAttachmentOwners,
            DayByDay.Api.Host.Configuration.QuestionAttachmentOwners
        >();
        builder.Services.AddScoped<
            DayByDay.Planning.Business.TaskItem.Abstractions.IQuestionHistorySource,
            DayByDay.Api.Host.Configuration.QuestionHistorySource
        >();
        builder.Services.AddDayByDayMcp();
        app = builder.Build();
        app.UseMiddleware<ApiErrorHandlingMiddleware>();
        app.MapMcpFor(oauth.User);
        await app.StartAsync();
        http.BaseAddress = new Uri(app.Urls.Single());
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
    }

    public async Task DisposeAsync()
    {
        http.Dispose();
        if (app != null)
        {
            await app.DisposeAsync();
        }
    }

    private void Configure(params string[] scopes) =>
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            oauth.Issue(scopes)
        );

    private async Task<JsonElement> Tool(string name, object arguments, int status = 200)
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
        Assert.Equal(status, (int)response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
        {
            body = body.Split('\n').First(line => line.StartsWith("data:", StringComparison.Ordinal))[5..];
        }
        var json = JsonSerializer.Deserialize<JsonElement>(body);
        return status == 200 ? json.GetProperty("result") : json;
    }

    private static JsonElement Data(JsonElement result)
    {
        Assert.False(
            result.TryGetProperty("isError", out var error) && error.GetBoolean(),
            result.ToString()
        );
        return result.GetProperty("structuredContent");
    }

    private async Task<string> NewTask(
        string title = "Plan the trip",
        string description = "",
        string? key = null
    )
    {
        var task = new
        {
            listId = "@default",
            title,
            description,
            dueDate = (string?)null,
            completed = false,
        };
        var result =
            key == null
                ? await Tool("task_create", new { task, detail = "Create a sample." })
                : await Tool(
                    "task_create",
                    new
                    {
                        task,
                        detail = "Create a sample.",
                        idempotencyKey = key,
                    }
                );
        return Data(result).GetProperty("result").GetString()!;
    }

    private async Task<JsonElement> Get(string id) => Data(await Tool("task_get", new { id }));

    private const string Detail = "Exercise the planner tools.";

    [PlanningFact]
    public async Task APartialUpdateLeavesAbsentFieldsAndNullClearsOnes()
    {
        Configure(McpScopes.PlanningWrite, McpScopes.PlanningRead);
        var id = await NewTask(description: "First line");
        var task = await Get(id);
        Assert.Equal("v1", task.GetProperty("etag").GetString());

        Data(
            await Tool(
                "task_update",
                new
                {
                    id,
                    task = new
                    {
                        etag = "v1",
                        descriptionAppend = "Second line",
                        priority = 3,
                        deadline = "2027-01-15",
                    },
                    detail = Detail,
                }
            )
        );
        task = await Get(id);
        Assert.Equal("First line\nSecond line", task.GetProperty("description").GetString());
        Assert.Equal("Plan the trip", task.GetProperty("title").GetString());
        Assert.Equal(3, task.GetProperty("priority").GetInt32());
        Assert.Equal("2027-01-15", task.GetProperty("deadline").GetString());

        Data(
            await Tool(
                "task_update",
                new
                {
                    id,
                    task = new { etag = "v2", deadline = (string?)null },
                    detail = Detail,
                }
            )
        );
        task = await Get(id);
        Assert.Equal(JsonValueKind.Null, task.GetProperty("deadline").ValueKind);
        Assert.Equal(3, task.GetProperty("priority").GetInt32());
        Assert.Equal("local_only", task.GetProperty("syncState").GetString());

        var stale = await Tool(
            "task_update",
            new
            {
                id,
                task = new { etag = "v1", title = "Late" },
                detail = Detail,
            }
        );
        Assert.True(stale.GetProperty("isError").GetBoolean());
        Assert.Contains("ETAG_CONFLICT", stale.ToString());
    }

    [PlanningFact]
    public async Task TaskListsAreCreatedRenamedAndDeletedWithTheirTasksMovedOrRemoved()
    {
        Configure(McpScopes.PlanningWrite, McpScopes.PlanningRead);
        var work = Data(await Tool("task_list_create", new { title = "Work", detail = Detail }))
            .GetProperty("result")
            .GetString()!;
        var home = Data(await Tool("task_list_create", new { title = "Home", detail = Detail }))
            .GetProperty("result")
            .GetString()!;
        Data(
            await Tool(
                "task_list_rename",
                new
                {
                    id = home,
                    title = "Home and garden",
                    detail = Detail,
                }
            )
        );
        var page = Data(await Tool("tasks_list", new { fields = "summary" }));
        Assert.Equal(
            ["Work", "Home and garden"],
            page.GetProperty("lists")
                .EnumerateArray()
                .Select(list => list.GetProperty("title").GetString()!)
                .ToArray()
        );

        var task = new
        {
            listId = work,
            title = "Write the report",
            description = "",
            dueDate = (string?)null,
            completed = false,
        };
        Data(await Tool("task_create", new { task, detail = Detail }));
        var refused = await Tool("task_list_delete", new { id = work, detail = Detail });
        Assert.True(refused.GetProperty("isError").GetBoolean());
        Assert.Contains("TASK_LIST_NOT_EMPTY", refused.ToString());
        var both = await Tool(
            "task_list_delete",
            new
            {
                id = work,
                moveToListId = home,
                deleteTasks = true,
                detail = Detail,
            }
        );
        Assert.True(both.GetProperty("isError").GetBoolean());

        Data(
            await Tool(
                "task_list_delete",
                new
                {
                    id = work,
                    moveToListId = home,
                    detail = Detail,
                }
            )
        );
        page = Data(await Tool("tasks_list", new { fields = "summary" }));
        Assert.Equal("Write the report", page.GetProperty("tasks")[0].GetProperty("title").GetString());
        Assert.Equal(home, page.GetProperty("tasks")[0].GetProperty("listId").GetString());
        Assert.Single(page.GetProperty("lists").EnumerateArray());

        Data(
            await Tool(
                "task_list_delete",
                new
                {
                    id = home,
                    deleteTasks = true,
                    detail = Detail,
                }
            )
        );
        page = Data(await Tool("tasks_list", new { }));
        Assert.Empty(page.GetProperty("tasks").EnumerateArray());
        Assert.Empty(page.GetProperty("lists").EnumerateArray());
    }

    [PlanningFact]
    public async Task AReadOnlyKeyCannotChangeTaskLists()
    {
        Configure(McpScopes.PlanningRead);
        var result = await Tool("task_list_create", new { title = "Nope", detail = Detail }, 403);
        Assert.Contains("FORBIDDEN", result.ToString());
    }

    [PlanningFact]
    public async Task ALongDescriptionIsAcceptedThroughMcp()
    {
        Configure(McpScopes.PlanningWrite, McpScopes.PlanningRead);
        var id = await NewTask(description: new string('x', 150_000));
        Assert.Equal(150_000, (await Get(id)).GetProperty("description").GetString()!.Length);
        var tooLong = await Tool(
            "task_create",
            new
            {
                task = new
                {
                    listId = "@default",
                    title = "t",
                    description = new string('y', 200_001),
                    dueDate = (string?)null,
                    completed = false,
                },
                detail = Detail,
            }
        );
        Assert.True(tooLong.GetProperty("isError").GetBoolean());
        Assert.Contains("DESCRIPTION_TOO_LONG", tooLong.ToString());
    }

    [PlanningFact]
    public async Task ChecklistItemsKeepTheOwnersTickAcrossRepeatedUpserts()
    {
        Configure(McpScopes.PlanningWrite, McpScopes.PlanningRead);
        var id = await NewTask();
        var items = new[]
        {
            new
            {
                key = "passport",
                text = "Check the passport",
                @checked = false,
            },
            new
            {
                key = "tickets",
                text = "Print the tickets",
                @checked = false,
            },
        };
        var first = Data(
            await Tool(
                "task_items_batch_upsert",
                new
                {
                    taskId = id,
                    items,
                    detail = Detail,
                }
            )
        );
        Assert.Equal(
            (2, 0, 0),
            (
                first.GetProperty("created").GetInt32(),
                first.GetProperty("updated").GetInt32(),
                first.GetProperty("unchanged").GetInt32()
            )
        );

        var list = Data(await Tool("task_items_list", new { taskId = id }));
        var passport = list.GetProperty("items")
            .EnumerateArray()
            .Single(item => item.GetProperty("key").GetString() == "passport");
        Data(
            await Tool(
                "task_item_update",
                new
                {
                    taskId = id,
                    itemId = passport.GetProperty("id").GetString(),
                    item = new { @checked = true },
                    detail = Detail,
                }
            )
        );

        var again = Data(
            await Tool(
                "task_items_batch_upsert",
                new
                {
                    taskId = id,
                    items,
                    detail = Detail,
                }
            )
        );
        Assert.Equal(
            (0, 0, 2),
            (
                again.GetProperty("created").GetInt32(),
                again.GetProperty("updated").GetInt32(),
                again.GetProperty("unchanged").GetInt32()
            )
        );
        Assert.Equal(
            (2, 1),
            (again.GetProperty("itemsTotal").GetInt32(), again.GetProperty("itemsChecked").GetInt32())
        );

        var summary = Data(await Tool("tasks_list", new { fields = "summary" }))
            .GetProperty("tasks")
            .EnumerateArray()
            .Single(task => task.GetProperty("id").GetString() == id);
        Assert.Equal(
            (2, 1),
            (summary.GetProperty("itemsTotal").GetInt32(), summary.GetProperty("itemsChecked").GetInt32())
        );

        var created = Data(
            await Tool(
                "task_item_create",
                new
                {
                    taskId = id,
                    item = new { text = "Water" },
                    detail = Detail,
                    idempotencyKey = "item-key-1",
                }
            )
        );
        var replay = Data(
            await Tool(
                "task_item_create",
                new
                {
                    taskId = id,
                    item = new { text = "Water" },
                    detail = Detail,
                    idempotencyKey = "item-key-1",
                }
            )
        );
        Assert.Equal(created.GetProperty("result").GetString(), replay.GetProperty("result").GetString());
        Assert.Equal(
            3,
            Data(await Tool("task_items_list", new { taskId = id })).GetProperty("itemsTotal").GetInt32()
        );

        var duplicate = await Tool(
            "task_items_batch_upsert",
            new
            {
                taskId = id,
                items = new[] { items[0], items[0] },
                detail = Detail,
            }
        );
        Assert.True(duplicate.GetProperty("isError").GetBoolean());
    }

    [PlanningFact]
    public async Task AQuestionAndItsHistoryNameTheAssistantThatWroteThem()
    {
        Configure(McpScopes.KnowledgeWrite, McpScopes.KnowledgeRead, McpScopes.PlanningRead);
        await Tool(
            "question_create",
            new
            {
                entry = new
                {
                    question = "Who wrote this?",
                    answer = "An assistant.",
                    tags = new[] { "sample" },
                },
                detail = Detail,
            }
        );
        var question = Data(await Tool("questions_list", new { })).GetProperty("items")[0];
        Assert.Equal("mcp", question.GetProperty("source").GetString());
        Assert.Equal("Muse", question.GetProperty("agent").GetString());
        var history = Data(
            await Tool(
                "record_history",
                new { kind = "question", recordId = question.GetProperty("id").GetString() }
            )
        );
        Assert.Equal("Muse", history.GetProperty("versions")[0].GetProperty("agent").GetString());
    }

    [PlanningFact]
    public async Task UndoLastReversesAWholeBatchAndHistoryListsItsSteps()
    {
        Configure(McpScopes.PlanningWrite, McpScopes.PlanningRead);
        var a = await NewTask("Alpha");
        var b = await NewTask("Beta");
        var batch = Data(
            await Tool(
                "tasks_batch_update",
                new
                {
                    items = new[]
                    {
                        new { id = a, task = new { etag = "v1", title = "Alpha 2" } },
                        new { id = b, task = new { etag = "v1", title = "Beta 2" } },
                    },
                    detail = Detail,
                }
            )
        );
        Assert.Equal(2, batch.GetProperty("succeeded").GetInt32());

        var history = Data(await Tool("record_history", new { kind = "task", recordId = a }));
        var versions = history.GetProperty("versions").EnumerateArray().ToArray();
        Assert.Equal(2, versions.Length);
        Assert.Equal("mcp", versions[0].GetProperty("source").GetString());
        Assert.All(versions, version => Assert.Equal("Muse", version.GetProperty("agent").GetString()));

        var undone = Data(await Tool("undo_last", new { detail = Detail }));
        Assert.Equal(2, undone.GetProperty("restored").GetArrayLength());
        Assert.Equal("Alpha", (await Get(a)).GetProperty("title").GetString());
        Assert.Equal("Beta", (await Get(b)).GetProperty("title").GetString());

        // The undo is itself one operation over both records, so undoing it redoes the whole batch.
        var redo = Data(
            await Tool(
                "undo_last",
                new
                {
                    kind = "task",
                    recordId = a,
                    detail = Detail,
                }
            )
        );
        Assert.Equal(2, redo.GetProperty("restored").GetArrayLength());
        Assert.Equal("Alpha 2", (await Get(a)).GetProperty("title").GetString());
        Assert.Equal("Beta 2", (await Get(b)).GetProperty("title").GetString());
    }

    [PlanningFact]
    public async Task AttachmentsRoundTripAndQuestionsNeedTheKnowledgeScope()
    {
        Configure(McpScopes.PlanningWrite, McpScopes.PlanningRead);
        var id = await NewTask();
        var file = Data(
            await Tool(
                "attachment_add",
                new
                {
                    kind = "task",
                    ownerId = id,
                    file = new { fileName = "notes.txt", text = "Receipts" },
                    detail = Detail,
                }
            )
        );
        var fileId = file.GetProperty("result").GetString()!;
        Assert.Equal(1, (await Get(id)).GetProperty("attachmentCount").GetInt32());
        var list = Data(await Tool("attachments_list", new { kind = "task", ownerId = id }));
        Assert.Equal("notes.txt", list.GetProperty("result")[0].GetProperty("fileName").GetString());
        var content = Data(await Tool("attachment_get", new { id = fileId }));
        Assert.Equal(
            "Receipts",
            System.Text.Encoding.UTF8.GetString(
                Convert.FromBase64String(content.GetProperty("contentBase64").GetString()!)
            )
        );

        var big = await Tool(
            "attachment_add",
            new
            {
                kind = "task",
                ownerId = id,
                file = new { fileName = "big.bin", contentBase64 = new string('A', 1_500_000) },
                detail = Detail,
            }
        );
        Assert.True(big.GetProperty("isError").GetBoolean());
        var question = await Tool(
            "attachment_add",
            new
            {
                kind = "question",
                ownerId = Guid.NewGuid(),
                file = new { fileName = "a.txt", text = "x" },
                detail = Detail,
            }
        );
        Assert.True(question.GetProperty("isError").GetBoolean());
        Assert.Contains("FORBIDDEN", question.ToString());
        Assert.Contains("knowledge:write", question.ToString());

        Data(await Tool("attachment_delete", new { id = fileId, detail = Detail }));
        Assert.Empty(
            Data(await Tool("attachments_list", new { kind = "task", ownerId = id }))
                .GetProperty("result")
                .EnumerateArray()
        );
    }

    [PlanningFact]
    public async Task AReadOnlyConnectionCannotChangeAnything()
    {
        Configure(McpScopes.PlanningRead);
        await Tool(
            "task_items_batch_upsert",
            new
            {
                taskId = "x",
                items = Array.Empty<object>(),
                detail = Detail,
            },
            403
        );
        await Tool("undo_last", new { detail = Detail }, 403);
        await Tool(
            "attachment_add",
            new
            {
                kind = "task",
                ownerId = "x",
                file = new { fileName = "a", text = "b" },
                detail = Detail,
            },
            403
        );
    }

    private static object NewEvent(string? id = null, object? more = null)
    {
        var fields = new Dictionary<string, object?>
        {
            ["id"] = id ?? Guid.NewGuid().ToString("N"),
            ["title"] = "Interview",
            ["description"] = "",
            ["zone"] = "America/Toronto",
            ["startUtc"] = "2026-12-22T15:00:00Z",
            ["endUtc"] = "2026-12-22T16:00:00Z",
        };
        foreach (var property in more?.GetType().GetProperties() ?? [])
        {
            fields[property.Name] = property.GetValue(more);
        }
        return fields;
    }

    private static object NewTaskWith(object more)
    {
        var fields = new Dictionary<string, object?>
        {
            ["listId"] = "@default",
            ["title"] = "Plan the trip",
            ["description"] = "",
            ["dueDate"] = null,
            ["completed"] = false,
        };
        foreach (var property in more.GetType().GetProperties())
        {
            fields[property.Name] = property.GetValue(more);
        }
        return fields;
    }

    [PlanningFact]
    public async Task EachRuleThatFailsIsNamedWithItsField()
    {
        Configure(
            McpScopes.PlanningRead,
            McpScopes.PlanningWrite,
            McpScopes.KnowledgeRead,
            McpScopes.KnowledgeWrite
        );
        async Task Refused(string tool, object arguments, string field, string rule)
        {
            var result = await Tool(tool, arguments);
            Assert.True(result.GetProperty("isError").GetBoolean(), $"{tool} {field}");
            var body = JsonSerializer.Deserialize<JsonElement>(
                result.GetProperty("content")[1].GetProperty("text").GetString()!
            );
            Assert.Equal("VALIDATION_ERROR", body.GetProperty("code").GetString());
            var details = body.GetProperty("details");
            Assert.Equal((tool, field), (tool, details.GetProperty("field").GetString()));
            var reason = details.GetProperty("reason").GetString()!;
            Assert.Contains(rule, reason);
            Assert.EndsWith(reason, body.GetProperty("message").GetString());
        }

        const string zone = "America/Toronto";
        var from = new DateOnly(2026, 12, 1);
        await Refused(
            "events_list",
            new
            {
                from,
                to = from.AddDays(90),
                zone,
            },
            "to",
            "1 to 62 days"
        );
        await Refused(
            "events_list",
            new
            {
                from,
                to = from,
                zone,
            },
            "to",
            "1 to 62 days"
        );
        await Refused(
            "events_list",
            new
            {
                from,
                to = from.AddDays(1),
                zone = "Mars/Base",
            },
            "zone",
            "IANA"
        );
        await Refused(
            "events_list",
            new
            {
                from,
                to = from.AddDays(1),
                zone,
                limit = 101,
            },
            "limit",
            "1 to 100"
        );
        await Refused("task_occurrences", new { from, to = from.AddDays(63) }, "to", "1 to 62 days");
        await Refused("tasks_list", new { limit = 0 }, "limit", "1 to 100");
        await Refused("tasks_list", new { offset = -1 }, "offset", "0 or more");
        await Refused("tasks_list", new { status = "late" }, "status", "open");
        await Refused(
            "tasks_list",
            new { dueFrom = from, dueTo = from.AddDays(-1) },
            "dueFrom",
            "must not be after"
        );

        async Task TaskRefused(object fields, string field, string rule) =>
            await Refused("task_create", new { task = NewTaskWith(fields), detail = Detail }, field, rule);
        await TaskRefused(new { title = " " }, "title", "1 to 1024");
        await TaskRefused(new { priority = 9 }, "priority", "3 (high)");
        await TaskRefused(new { recurrence = "hourly" }, "recurrence", "RRULE");
        await TaskRefused(new { provider = "gmail" }, "externalId", "with provider");
        await TaskRefused(new { externalId = "a@example.test" }, "provider", "with externalId");

        async Task EventRefused(object fields, string field, string rule) =>
            await Refused(
                "event_create",
                new { @event = NewEvent(more: fields), detail = Detail },
                field,
                rule
            );
        await EventRefused(new { id = "not-a-uuid" }, "id", "UUID");
        await EventRefused(new { endUtc = "2026-12-22T14:00:00Z" }, "endUtc", "after the start");
        await EventRefused(new { dueDate = "2026-12-22" }, "startUtc", "or dueDate");
        await EventRefused(new { meetingLink = "http://meet.example.test" }, "meetingLink", "https");
        await EventRefused(new { recurrence = "hourly" }, "recurrence", "daily");
        await EventRefused(new { recurrenceCount = 3 }, "recurrence", "daily");
        await EventRefused(
            new { recurrence = "daily", recurrenceInterval = 100 },
            "recurrenceInterval",
            "1 to 99"
        );
        await EventRefused(new { recurrence = "daily", recurrenceCount = 1 }, "recurrenceCount", "2 to 999");
        await EventRefused(
            new
            {
                recurrence = "daily",
                recurrenceCount = 3,
                recurrenceUntil = "2026-12-31",
            },
            "recurrenceUntil",
            "not both"
        );
        await EventRefused(
            new { recurrence = "daily", recurrenceUntil = "2026-12-01" },
            "recurrenceUntil",
            "on or after"
        );
        await EventRefused(
            new { recurrence = "weekly", recurrenceDays = new[] { "MO" } },
            "recurrenceDays",
            "first date"
        );

        await Refused(
            "task_update",
            new
            {
                id = "t",
                task = new { title = "T" },
                detail = Detail,
            },
            "etag",
            "etag"
        );
        await Refused(
            "event_update",
            new { @event = new { etag = "v1" }, detail = Detail },
            "event.id",
            "id"
        );
        await Refused(
            "event_update",
            new { @event = new { id = Guid.NewGuid().ToString("N") }, detail = Detail },
            "etag",
            "etag"
        );
        foreach (var tool in new[] { "tasks_batch_delete", "events_batch_delete", "tasks_batch_create" })
        {
            await Refused(tool, new { items = Array.Empty<object>(), detail = Detail }, "items", "1 to 100");
        }
        await Refused("record_history", new { kind = "note" }, "kind", "task, event or question");
        await Refused("record_history", new { kind = "task", recordId = "one" }, "recordId", "ID");
        await Refused("record_history", new { kind = "task", limit = 0 }, "limit", "1 to 100");
        await Refused("record_history", new { kind = "question", recordId = "one" }, "recordId", "ID");
        await Refused("undo_last", new { operation = "one", detail = Detail }, "operation", "operation ID");
        await Refused("attachments_list", new { kind = "note", ownerId = "one" }, "kind", "task, event");
        var id = await NewTask();
        async Task FileRefused(object file, string field, string rule) =>
            await Refused(
                "attachment_add",
                new
                {
                    kind = "task",
                    ownerId = id,
                    file,
                    detail = Detail,
                },
                field,
                rule
            );
        await FileRefused(new { fileName = "a/b.txt", text = "x" }, "fileName", "slashes");
        await FileRefused(new { fileName = "a.txt" }, "contentBase64", "either");
        await FileRefused(new { fileName = "a.bin", contentBase64 = "%%%" }, "contentBase64", "base64");
        await FileRefused(
            new { fileName = "a.bin", contentBase64 = new string('A', 1_500_000) },
            "file",
            "1 MiB"
        );

        async Task QuestionRefused(
            object? question,
            object? answer,
            string[] tags,
            string field,
            string rule
        ) =>
            await Refused(
                "question_create",
                new
                {
                    entry = new
                    {
                        question,
                        answer,
                        tags,
                    },
                    detail = Detail,
                },
                field,
                rule
            );
        await QuestionRefused(" ", null, [], "question", "1 to 500");
        await QuestionRefused("Q?", new string('a', 8001), [], "answer", "8000");
        await QuestionRefused("Q?", null, [.. Enumerable.Range(0, 13).Select(n => "t" + n)], "tags", "12");
        await QuestionRefused("Q?", null, ["a/b"], "tags", "48 letters");
        await Refused("questions_list", new { limit = 0 }, "limit", "1 to 100");
        await Refused("questions_list", new { tag = "a/b" }, "tag", "48 letters");
        var saved = await Tool(
            "question_create",
            new
            {
                entry = new
                {
                    question = "Q?",
                    answer = (string?)null,
                    tags = Array.Empty<string>(),
                },
                detail = Detail,
            }
        );
        await Refused(
            "question_update",
            new
            {
                id = Data(saved).GetProperty("result").GetString(),
                entry = new { answer = "A" },
                detail = Detail,
            },
            "version",
            "version"
        );
    }

    [PlanningFact]
    public async Task ACreateForSomethingThatIsThereReturnsItAndSaysThatNothingWasCreated()
    {
        Configure(McpScopes.PlanningRead, McpScopes.PlanningWrite);
        const string task = "Nothing was created. The planner already has this task.";
        const string appointment = "Nothing was created. The planner already has this event.";
        static string[] Texts(JsonElement result) =>
            [
                .. result
                    .GetProperty("content")
                    .EnumerateArray()
                    .Select(block => block.GetProperty("text").GetString()!),
            ];

        var source = new { provider = "gmail", externalId = "<Invite-1@mail.example.test>" };
        var first = await Tool("task_create", new { task = NewTaskWith(source), detail = Detail });
        Assert.DoesNotContain(task, Texts(first));
        Assert.Equal("Task created.", activity.Last.Outcome);

        // The same email in another language is the same source.
        var again = await Tool(
            "task_create",
            new
            {
                task = NewTaskWith(
                    new
                    {
                        title = "Planejar a viagem",
                        provider = "Gmail",
                        externalId = "Invite-1@mail.example.test",
                    }
                ),
                detail = Detail,
                idempotencyKey = "again-1",
            }
        );
        var id = Data(first).GetProperty("result").GetString();
        Assert.Equal(id, Data(again).GetProperty("result").GetString());
        Assert.Contains(task, Texts(again));
        Assert.Equal((task, "succeeded"), (activity.Last.Outcome, activity.Last.Status));
        Assert.EndsWith("task=" + id, activity.Last.Target);
        // A repeated key returns the whole first answer, with the note.
        var replay = await Tool(
            "task_create",
            new
            {
                task = NewTaskWith(
                    new
                    {
                        title = "Planejar a viagem",
                        provider = "Gmail",
                        externalId = "Invite-1@mail.example.test",
                    }
                ),
                detail = Detail,
                idempotencyKey = "again-1",
            }
        );
        Assert.Contains(task, Texts(replay));

        // A second item of one source is the first one again, inside a batch as well.
        var batch = await Tool(
            "tasks_batch_create",
            new
            {
                items = new[]
                {
                    new { task = NewTaskWith(source) },
                    new { task = NewTaskWith(new { title = "Pack the bags" }) },
                    new { task = NewTaskWith(new { title = "  pack THE bags " }) },
                },
                detail = Detail,
            }
        );
        var results = Data(batch).GetProperty("results").EnumerateArray().ToArray();
        Assert.Equal(id, results[0].GetProperty("id").GetString());
        Assert.True(results[0].GetProperty("existing").GetBoolean());
        Assert.Equal(JsonValueKind.Null, results[1].GetProperty("existing").ValueKind);
        Assert.Equal(results[1].GetProperty("id").GetString(), results[2].GetProperty("id").GetString());
        Assert.Equal("Batch of 3: 3 succeeded, 0 failed. 2 already in the planner.", activity.Last.Outcome);
        Assert.Contains(activity.Last.Outcome, Texts(batch));
        Assert.Equal(
            2,
            Data(await Tool("tasks_list", new { })).GetProperty("tasks").EnumerateArray().Count()
        );

        // Twenty-one copies of one invitation are one event, whatever ID each request proposes.
        var ids = new HashSet<string>();
        for (var copy = 0; copy < 21; copy++)
        {
            var result = await Tool(
                "event_create",
                new
                {
                    @event = NewEvent(
                        more: new
                        {
                            title = "Interview, notice " + copy,
                            provider = "outlook-calendar",
                            externalId = "AAMkAGI2",
                        }
                    ),
                    detail = Detail,
                }
            );
            ids.Add(Data(result).GetProperty("result").GetString()!);
            Assert.Equal(copy > 0, Texts(result).Contains(appointment));
        }
        var only = Assert.Single(ids);
        Assert.Equal((appointment, "primary event=" + only), (activity.Last.Outcome, activity.Last.Target));
        var events = Data(
            await Tool(
                "events_list",
                new
                {
                    from = "2026-12-22",
                    to = "2026-12-23",
                    zone = "America/Toronto",
                }
            )
        );
        Assert.Single(events.GetProperty("events").EnumerateArray());
    }

    [PlanningFact]
    public async Task OneUndoBringsBackEverythingThatABatchDeleted()
    {
        Configure(McpScopes.PlanningRead, McpScopes.PlanningWrite);
        var list = Data(await Tool("tasks_list", new { }));
        Assert.Empty(list.GetProperty("tasks").EnumerateArray());
        foreach (var title in new[] { "Alpha", "Beta", "Gamma" })
        {
            await NewTask(title);
        }
        async Task<JsonElement[]> Tasks() =>
            [.. Data(await Tool("tasks_list", new { })).GetProperty("tasks").EnumerateArray()];
        var removed = Data(
            await Tool(
                "tasks_batch_delete",
                new
                {
                    items = (await Tasks()).Select(task => new
                    {
                        id = task.GetProperty("id").GetString(),
                        listId = task.GetProperty("listId").GetString(),
                        etag = task.GetProperty("etag").GetString(),
                    }),
                    detail = Detail,
                }
            )
        );
        Assert.Equal(3, removed.GetProperty("succeeded").GetInt32());
        Assert.Empty(await Tasks());
        var undone = Data(await Tool("undo_last", new { detail = Detail }));
        Assert.Equal(3, undone.GetProperty("restored").GetArrayLength());
        Assert.Equal(3, (await Tasks()).Length);

        for (var hour = 10; hour < 13; hour++)
        {
            Data(
                await Tool(
                    "event_create",
                    new
                    {
                        @event = NewEvent(
                            more: new
                            {
                                startUtc = $"2026-12-22T{hour}:00:00Z",
                                endUtc = $"2026-12-22T{hour}:30:00Z",
                            }
                        ),
                        detail = Detail,
                    }
                )
            );
        }
        async Task<JsonElement[]> Events() =>
            [
                .. Data(
                        await Tool(
                            "events_list",
                            new
                            {
                                from = "2026-12-22",
                                to = "2026-12-23",
                                zone = "UTC",
                            }
                        )
                    )
                    .GetProperty("events")
                    .EnumerateArray(),
            ];
        removed = Data(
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
            )
        );
        Assert.Equal(3, removed.GetProperty("succeeded").GetInt32());
        Assert.Empty(await Events());
        undone = Data(await Tool("undo_last", new { kind = "event", detail = Detail }));
        Assert.Equal(3, undone.GetProperty("restored").GetArrayLength());
        Assert.Equal(3, (await Events()).Length);
    }

    private sealed class QuietLog : DayByDay.Common.Infrastructure.Telemetry.IChangeLog
    {
        public Task Record(
            string action,
            string target,
            params DayByDay.Common.Infrastructure.Telemetry.FieldChange[] changes
        ) => Task.CompletedTask;
    }

    [PlanningFact]
    public async Task AQuestionPatchKeepsAbsentFieldsAndItsHistoryUndoesOverMcp()
    {
        Configure(
            McpScopes.KnowledgeRead,
            McpScopes.KnowledgeWrite,
            McpScopes.PlanningRead,
            McpScopes.PlanningWrite
        );
        var created = Data(
            await Tool(
                "question_create",
                new
                {
                    entry = new
                    {
                        question = "Which day suits the review?",
                        answer = "Tuesday",
                        tags = new[] { "review" },
                    },
                    detail = Detail,
                }
            )
        );
        var id = created.GetProperty("result").GetString()!;

        Data(
            await Tool(
                "question_update",
                new
                {
                    id,
                    entry = new { version = 1, answerAppend = "Not before ten." },
                    detail = Detail,
                }
            )
        );
        var question = Data(await Tool("question_get", new { id }));
        Assert.Equal("Tuesday\nNot before ten.", question.GetProperty("answer").GetString());
        Assert.Equal("Which day suits the review?", question.GetProperty("question").GetString());
        Assert.Equal("review", question.GetProperty("tags")[0].GetString());
        Assert.Equal(2, question.GetProperty("version").GetInt32());

        var history = Data(await Tool("record_history", new { kind = "question", recordId = id }));
        Assert.Equal(2, history.GetProperty("versions").GetArrayLength());
        Data(
            await Tool(
                "undo_last",
                new
                {
                    kind = "question",
                    recordId = id,
                    detail = Detail,
                }
            )
        );
        question = Data(await Tool("question_get", new { id }));
        Assert.Equal("Tuesday", question.GetProperty("answer").GetString());
    }

    [PlanningFact]
    public async Task QuestionHistoryNeedsTheKnowledgeScope()
    {
        Configure(McpScopes.PlanningRead);
        var denied = await Tool(
            "record_history",
            new { kind = "question", recordId = Guid.NewGuid().ToString("D") }
        );
        Assert.True(denied.GetProperty("isError").GetBoolean());
        Assert.Contains("FORBIDDEN", denied.ToString());
    }

    private sealed class Recorder : IActivityService
    {
        // How the last call ended, as the log keeps it.
        public (string Status, string Target, string Outcome) Last { get; private set; }

        public Task<Guid> Start(
            string action,
            string target,
            string detail,
            CancellationToken ct,
            string source = "mcp"
        ) => Task.FromResult(Guid.NewGuid());

        public Task<bool> Finish(Guid id, string status, string target, string outcome, CancellationToken ct)
        {
            Last = (status, target, outcome);
            return Task.FromResult(true);
        }

        public Task<Guid> Append(ActivityAppendRequestDto request, Guid? mcpEntryId, CancellationToken ct) =>
            Task.FromResult(mcpEntryId ?? Guid.NewGuid());

        public Task<ActivityPageDto> List(
            int offset,
            int limit,
            string? status,
            string? action,
            string? source,
            Guid? interactionId,
            CancellationToken ct,
            bool changesOnly = false,
            bool includeChanges = false,
            string? target = null,
            string? search = null
        ) => Task.FromResult(new ActivityPageDto([], false, 0));
    }
}
