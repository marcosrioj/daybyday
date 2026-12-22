using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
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
    private readonly McpKeyStore keys;
    private readonly Recorder activity = new();
    private WebApplication? app;

    public McpPlannerTests(PlanningDatabase database)
    {
        this.database = database;
        keys = new McpKeyStore(new MemoryDocuments());
    }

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
        builder.Services.AddSingleton(keys);
        builder.Services.AddSingleton(
            new McpIdempotencyStore(new MemoryIdempotencyRecords(), TimeProvider.System)
        );
        builder.Services.AddScoped<RequestCorrelation>();
        builder.Services.AddSingleton<IActivityService>(activity);
        builder.Services.AddSingleton(database.Source);
        builder.Services.AddSingleton<DayByDay.Planning.Business.TaskItem.Abstractions.IGoogleCalendarCredentials>(
            new NoGoogle()
        );
        builder.Services.AddSingleton<ICurrentUser>(new TestUser(Guid.NewGuid()));
        builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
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
        app.Use(
            async (context, next) =>
            {
                await McpAccess.Validate(context.Request, context.RequestAborted);
                await next(context);
            }
        );
        app.MapMcp(McpAccess.Path);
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
            keys.Issue(new(scopes, keys.Status(null).KeyId), default)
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
    public async Task SyncToolsListConflictsRefuseUnknownChoicesAndNeedWriteAccess()
    {
        Configure(McpScopes.PlanningWrite, McpScopes.PlanningRead);
        var page = Data(await Tool("sync_conflicts", new { }));
        Assert.Empty(page.GetProperty("conflicts").EnumerateArray());

        var unknown = await Tool(
            "sync_resolve",
            new
            {
                kind = "task",
                id = Guid.NewGuid().ToString("D"),
                keep = "both",
                detail = Detail,
            }
        );
        Assert.True(unknown.GetProperty("isError").GetBoolean());
        Assert.Contains("VALIDATION_ERROR", unknown.ToString());
        var none = await Tool(
            "sync_resolve",
            new
            {
                kind = "task",
                id = Guid.NewGuid().ToString("D"),
                keep = "mine",
                detail = Detail,
            }
        );
        Assert.True(none.GetProperty("isError").GetBoolean());
        Assert.Contains("NOT_FOUND", none.ToString());

        Configure(McpScopes.PlanningRead);
        Assert.Contains("FORBIDDEN", (await Tool("sync_run", new { detail = Detail }, 403)).ToString());
        Assert.Contains(
            "FORBIDDEN",
            (
                await Tool(
                    "sync_resolve",
                    new
                    {
                        kind = "task",
                        id = Guid.NewGuid().ToString("D"),
                        keep = "mine",
                        detail = Detail,
                    },
                    403
                )
            ).ToString()
        );
    }

    [PlanningFact]
    public async Task ADescriptionAboveTheOldGoogleLimitIsAcceptedThroughMcp()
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
    public async Task ReadOnlyKeysSeeTheReadToolsAndSyncStatusCountsLocalRecords()
    {
        Configure(McpScopes.PlanningWrite, McpScopes.PlanningRead);
        await NewTask();
        Configure(McpScopes.PlanningRead);
        var status = Data(await Tool("sync_status", new { }));
        Assert.Equal(1, status.GetProperty("localOnly").GetInt32());
        Assert.False(status.GetProperty("googleConnected").GetBoolean());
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

    private sealed class NoGoogle
        : DayByDay.Planning.Business.TaskItem.Abstractions.IGoogleCalendarCredentials
    {
        public ValueTask<string?> GetAccessToken(CancellationToken ct) => ValueTask.FromResult<string?>(null);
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
        public Task<Guid> Start(
            string action,
            string target,
            string detail,
            CancellationToken ct,
            string source = "mcp"
        ) => Task.FromResult(Guid.NewGuid());

        public Task<bool> Finish(
            Guid id,
            string status,
            string target,
            string outcome,
            CancellationToken ct
        ) => Task.FromResult(true);

        public Task<Guid> Append(
            ActivityAppendRequestDto request,
            Guid? mcpEntryId,
            bool viaApi,
            CancellationToken ct
        ) => Task.FromResult(mcpEntryId ?? Guid.NewGuid());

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
