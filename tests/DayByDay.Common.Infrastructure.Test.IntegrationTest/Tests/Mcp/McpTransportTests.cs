using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DayByDay.Api.Host.Middleware;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Planning.Business.Overview.Extensions;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed partial class McpTransportTests : IAsyncLifetime
{
    private readonly HttpClient http = new(new SocketsHttpHandler { UseProxy = false });
    private readonly Activity activity = new();
    private readonly Calendar calendar = new();
    private readonly Questions questions = new();
    private readonly Mail mail = new();
    private readonly Tasks tasks;
    private readonly McpKeyStore keys;
    private readonly MemoryIdempotencyRecords records = new();
    private readonly StepClock clock = new();
    private readonly WebApplication app;

    public McpTransportTests()
    {
        keys = new McpKeyStore(new MemoryDocuments());
        tasks = new Tasks(activity);
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 64 * 1024);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(keys);
        builder.Services.AddSingleton(new McpIdempotencyStore(records, clock));
        builder.Services.AddScoped<RequestCorrelation>();
        builder.Services.AddSingleton<IActivityService>(activity);
        builder.Services.AddSingleton<IGoogleTasksService>(tasks);
        builder.Services.AddSingleton<ICalendarService>(calendar);
        builder.Services.AddSingleton<ITaskPatchService>(tasks);
        builder.Services.AddSingleton<IEventPatchService>(calendar);
        builder.Services.AddSingleton<IQuestionService>(questions);
        builder.Services.AddSingleton<IQuestionPatchService>(questions);
        builder.Services.AddSingleton<IMailService>(mail);
        builder.Services.AddSingleton<TimeProvider>(clock);
        builder.Services.AddOverviewBusiness();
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
    }

    public async Task InitializeAsync()
    {
        await app.StartAsync();
        http.BaseAddress = new Uri(app.Urls.Single());
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
    }

    public async Task DisposeAsync()
    {
        try
        {
            http.Dispose();
            await app.DisposeAsync();
        }
        finally { }
    }

    private void Configure(params string[] scopes)
    {
        var key = keys.Issue(new(scopes, keys.Status(null).KeyId), default);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    [Fact]
    public async Task EachDocumentedScopeMatchesToolDiscovery()
    {
        var guide = Path.Combine(ArchitectureTests.Root, "docs", "integrations", "mcp.md");
        var table = File.ReadLines(guide)
            .Where(line => line.StartsWith('|'))
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries))
            .Where(cells => cells.Length >= 4 && Regex.IsMatch(cells[1], "^`[a-z]+:[a-z]+`$"))
            .ToDictionary(cells => cells[1].Trim('`'), cells => cells[2]);
        var scopes = typeof(McpScopes).GetFields().Select(field => (string)field.GetValue(null)!);
        Assert.Equal(scopes.Order(), table.Keys.Order());
        foreach (var (scope, names) in table)
        {
            Configure(scope);
            var result = await Call("tools/list", new { });
            var actual = result
                .GetProperty("tools")
                .EnumerateArray()
                .Select(tool => tool.GetProperty("name").GetString());
            var documented = names.Split(',', StringSplitOptions.TrimEntries).Select(name => name.Trim('`'));
            Assert.Equal(documented.Order(), actual.Order());
        }
    }

    private async Task<JsonElement> Call(string method, object parameters, int status = 200)
    {
        using var response = await http.PostAsJsonAsync(
            McpAccess.Path,
            new
            {
                jsonrpc = "2.0",
                id = 1,
                method,
                @params = parameters,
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

    [Fact]
    public async Task PlanningDiscoveryDistinguishesCreationOptionsFromSafeUpdates()
    {
        Configure("planning:write");
        var tools = (await Call("tools/list", new { })).GetProperty("tools");
        JsonElement Fields(string tool, string input) =>
            tools
                .EnumerateArray()
                .Single(entry => entry.GetProperty("name").GetString() == tool)
                .GetProperty("inputSchema")
                .GetProperty("properties")
                .GetProperty(input)
                .GetProperty("properties");

        var createEvent = Fields("event_create", "event");
        var updateEvent = Fields("event_update", "event");
        foreach (
            var field in new[]
            {
                "recurrenceInterval",
                "recurrenceDays",
                "recurrenceCount",
                "recurrenceUntil",
            }
        )
        {
            Assert.True(createEvent.TryGetProperty(field, out _));
            Assert.True(updateEvent.TryGetProperty(field, out _));
        }
        Assert.True(updateEvent.TryGetProperty("reminders", out _));
        Assert.False(updateEvent.TryGetProperty("seriesId", out _));

        var createTask = Fields("task_create", "task");
        var updateTask = Fields("task_update", "task");
        Assert.True(createTask.TryGetProperty("parentId", out _));
        Assert.True(updateTask.TryGetProperty("parentId", out _));
        Assert.True(createTask.TryGetProperty("deadline", out _));
        Assert.True(updateTask.TryGetProperty("deadline", out _));
        Assert.True(updateTask.TryGetProperty("clearDeadline", out _));
        Assert.True(createTask.TryGetProperty("recurrence", out _));
        Assert.True(updateTask.TryGetProperty("descriptionAppend", out _));
        Assert.True(updateTask.TryGetProperty("priority", out _));
        Assert.True(updateEvent.TryGetProperty("scope", out _));
        Assert.Equal(
            ["completed", "dueDate", "etag", "listId"],
            Fields("task_completion", "completion").EnumerateObject().Select(field => field.Name).Order()
        );
        Assert.Equal(
            ["completed", "etag"],
            Fields("event_completion", "completion").EnumerateObject().Select(field => field.Name).Order()
        );
    }

    [Fact]
    public async Task TasksListPassesEveryFilterToTheServiceAndTaskGetReadsOneTask()
    {
        Configure("planning:read");
        await Call(
            "tools/call",
            new
            {
                name = "tasks_list",
                arguments = new
                {
                    status = "open",
                    dueFrom = "2026-12-01",
                    dueTo = "2026-12-31",
                    deadlineFrom = "2026-12-05",
                    deadlineTo = "2026-12-06",
                    search = "reuniao",
                    fields = "summary",
                    offset = 2,
                    limit = 5,
                },
            }
        );
        Assert.Equal(
            new GoogleTaskQueryDto(
                null,
                "open",
                new(2026, 12, 1),
                new(2026, 12, 31),
                new(2026, 12, 5),
                new(2026, 12, 6),
                "reuniao",
                "summary",
                2,
                5
            ),
            tasks.LastFilter
        );
        await Call("tools/call", new { name = "tasks_list", arguments = new { } });
        Assert.Equal(new GoogleTaskQueryDto(), tasks.LastFilter);

        var read = await Call("tools/call", new { name = "task_get", arguments = new { id = "t1" } });
        var text = read.GetProperty("content")[0].GetProperty("text").GetString()!;
        Assert.Equal(
            "Complete description",
            JsonSerializer.Deserialize<JsonElement>(text).GetProperty("description").GetString()
        );
        Assert.Equal("task=t1", activity.Last.Target);
        var missing = await Call("tools/call", new { name = "task_get", arguments = new { id = "missing" } });
        Assert.True(missing.GetProperty("isError").GetBoolean());
    }

    [Fact]
    public async Task WriteToolsExplainOptionalBrowserFormattingForDescriptionsAndAnswers()
    {
        Configure("planning:write", "knowledge:write");
        var tools = (await Call("tools/list", new { })).GetProperty("tools");
        foreach (var record in new[] { "task", "event", "question" })
        {
            foreach (var action in new[] { "create", "update" })
            {
                var name = $"{record}_{action}";
                var hint = tools
                    .EnumerateArray()
                    .Single(tool => tool.GetProperty("name").GetString() == name)
                    .GetProperty("description")
                    .GetString();
                Assert.Contains(record == "question" ? "answer" : "description", hint);
                Assert.Contains("plain text", hint);
                Assert.Contains("Markdown", hint);
                Assert.Contains("JSON", hint);
                Assert.Contains("Preserve", hint);
            }
        }
    }

    [Fact]
    public async Task TaskOccurrencesUseAnExclusiveRangeAndCannotBeUsedForWrites()
    {
        Configure("planning:read");
        var from = new DateOnly(2026, 3, 8);
        var to = from.AddDays(2);
        var invalid = await Tool(
            "task_occurrences",
            new
            {
                from,
                to,
                limit = 101,
            }
        );
        Assert.True(invalid.GetProperty("isError").GetBoolean());
        Assert.Empty(tasks.Ranges);
        foreach (var offset in new[] { 0, 1 })
        {
            var result = await Tool(
                "task_occurrences",
                new
                {
                    from,
                    to,
                    offset,
                    limit = 1,
                }
            );
            var text = result.GetProperty("content")[0].GetProperty("text").GetString();
            var page = JsonSerializer.Deserialize<JsonElement>(text!);
            Assert.Equal(offset == 0, page.GetProperty("hasMore").GetBoolean());
            var row = Assert.Single(page.GetProperty("occurrences").EnumerateArray());
            Assert.True(row.GetProperty("readOnly").GetBoolean());
            Assert.Equal("mcp/" + offset, row.GetProperty("id").GetString());
            Assert.Equal("Every day", row.GetProperty("recurrence").GetString());
            Assert.Equal("from=2026-03-08 to=2026-03-10", activity.Last.Target);
            Assert.DoesNotContain("Private", JsonSerializer.Serialize(activity.Last));
        }
        Assert.Equal([(from, to), (from, to)], tasks.Ranges);
        await Tool("task_completion", new { }, 403);
        await Tool("event_completion", new { }, 403);

        Configure("planning:write");
        await Tool("task_occurrences", new { from, to }, 403);
        foreach (var name in new[] { "task_completion", "task_update", "task_delete" })
        {
            await Tool(name, new { id = "mcp/0", detail = "Attempt a read-only action." }, 422);
            Assert.Equal("invalid_arguments", activity.Last.Outcome);
            Assert.Empty(activity.Last.Target);
        }
        Assert.Empty(tasks.Completions);
    }

    [Fact]
    public async Task CompletionRequiresExplicitStateAndRecordsOnlyTheSelectedTarget()
    {
        Configure("planning:write");
        const string detail = "Change the selected occurrence.";
        const string etag = "private-version";
        var task = new GoogleTaskCompletionRequestDto(etag, "sample", new DateOnly(2026, 3, 8), true);
        await Tool("task_completion", new { id = "one", completion = task }, 422);
        Assert.Equal("invalid_detail", activity.Last.Outcome);
        var incomplete = await Tool(
            "task_completion",
            new
            {
                id = "one",
                completion = new
                {
                    etag,
                    listId = "sample",
                    completed = true,
                },
                detail,
            }
        );
        Assert.True(incomplete.GetProperty("isError").GetBoolean());
        Assert.Empty(tasks.Completions);
        await Tool(
            "task_completion",
            new
            {
                id = "one",
                completion = task,
                detail,
            }
        );
        Assert.Equal(("one", task), Assert.Single(tasks.Completions));
        Assert.Equal("list=sample task=one", activity.Last.Target);
        Assert.Equal("Task completed.", activity.Last.Outcome);

        const string id = "series_20260308";
        var missingState = await Tool(
            "event_completion",
            new
            {
                id,
                completion = new { etag },
                detail,
            }
        );
        Assert.True(missingState.GetProperty("isError").GetBoolean());
        Assert.Empty(calendar.Completions);
        var completion = new CalendarCompletionRequestDto(etag, false);
        await Tool(
            "event_completion",
            new
            {
                id,
                completion,
                detail,
            }
        );
        Assert.Equal((id, completion), Assert.Single(calendar.Completions));
        Assert.Equal("primary event=" + id, activity.Last.Target);
        Assert.Equal("Calendar occurrence reopened.", activity.Last.Outcome);
        Assert.DoesNotContain(etag, JsonSerializer.Serialize(activity.Entries));
    }

    [Fact]
    public async Task ScopedCallsRecordResultsBeforeReplyingAndKeepProviderContentPrivate()
    {
        Configure("planning:read");
        var info = await Call(
            "initialize",
            new
            {
                protocolVersion = "2025-11-25",
                capabilities = new { },
                clientInfo = new { name = "fixture", version = "1" },
            }
        );
        Assert.Contains("activity_append", info.GetProperty("instructions").GetString());
        Assert.Contains("Markdown", info.GetProperty("instructions").GetString());
        Assert.Contains("JSON", info.GetProperty("instructions").GetString());
        var tools = await Call("tools/list", new { });
        Assert.Equal(
            [
                "attachment_get",
                "attachments_list",
                "changes_since",
                "events_list",
                "record_history",
                "search_all",
                "sync_conflicts",
                "sync_status",
                "task_get",
                "task_items_list",
                "task_occurrences",
                "tasks_list",
                "today_context",
            ],
            tools
                .GetProperty("tools")
                .EnumerateArray()
                .Select(tool => tool.GetProperty("name").GetString())
                .OrderBy(name => name)
        );
        await Call("tools/call", new { name = "task_create", arguments = new { } }, 403);
        Assert.Equal("failed", activity.Last.Status);
        var read = await Call("tools/call", new { name = "tasks_list", arguments = new { limit = 1 } });
        Assert.Equal("succeeded", activity.Last.Status);
        Assert.Equal(activity.Last.Id, read.GetProperty("_meta").GetProperty("interactionId").GetGuid());
        Assert.Empty(activity.Last.Detail);

        Configure("planning:write", "activity:write", "activity:read");
        var schema = await Call("tools/list", new { });
        var writes = schema
            .GetProperty("tools")
            .EnumerateArray()
            .Where(tool => tool.GetProperty("name").GetString() is not ("activity_list" or "changes_since"))
            .ToArray();
        Assert.Equal(23, writes.Length);
        foreach (var writeTool in writes)
        {
            var required = writeTool.GetProperty("inputSchema").GetProperty("required");
            Assert.Contains("detail", required.EnumerateArray().Select(item => item.GetString()));
        }
        var task = new
        {
            listId = "sample",
            title = "private sample",
            description = "## Checklist\r\n\r\n- [ ] Verify  {\"count\":2,\"room\":\"A\"}\r\n",
            dueDate = (string?)null,
            completed = false,
        };
        await Call("tools/call", new { name = "task_create", arguments = new { task } }, 422);
        Assert.Equal("invalid_detail", activity.Last.Outcome);
        Assert.Equal(0, tasks.Creates);

        var write = await Call(
            "tools/call",
            new { name = "task_create", arguments = new { task, detail = "Requested at planning time." } }
        );
        Assert.Equal(1, tasks.Creates);
        Assert.Equal(task.description, tasks.CreatedDescription);
        Assert.Equal("succeeded", activity.Last.Status);
        Assert.Equal("list=sample task=created", activity.Last.Target);
        Assert.DoesNotContain(task.title, JsonSerializer.Serialize(activity.Last));
        Assert.DoesNotContain("Checklist", JsonSerializer.Serialize(activity.Last));
        var interactionId = write.GetProperty("_meta").GetProperty("interactionId").GetGuid();

        await Call(
            "tools/call",
            new { name = "activity_append", arguments = new { interactionId, detail = "Verified." } }
        );
        Assert.Equal(interactionId, activity.Last.InteractionId);
        Assert.Equal("succeeded", activity.Last.Status);
        Assert.Equal("Verified.", activity.Last.Detail);

        var failed = await Call(
            "tools/call",
            new
            {
                name = "task_delete",
                arguments = new
                {
                    id = "missing",
                    listId = "sample",
                    etag = "v1",
                    detail = "Requested deletion.",
                },
            }
        );
        Assert.Equal("failed", activity.Last.Status);
        Assert.DoesNotContain("private response", activity.Last.Outcome);
        Assert.True(failed.GetProperty("isError").GetBoolean());
        Assert.Equal(activity.Last.Id, failed.GetProperty("_meta").GetProperty("interactionId").GetGuid());
        Assert.DoesNotContain("private response", failed.GetRawText());
        Assert.Equal(6, activity.Entries.Count);

        var @event = new
        {
            id = "826721c630dd44abb1d7268f1e056134",
            title = "Private calendar fixture",
            description = "",
            zone = "America/Vancouver",
            dueDate = "2026-12-18",
        };
        await Call(
            "tools/call",
            new { name = "event_create", arguments = new { @event, detail = "Block a planning day." } }
        );
        Assert.Equal("succeeded", activity.Last.Status);
        Assert.Equal("primary event=" + @event.id, activity.Last.Target);
        Assert.DoesNotContain(@event.title, JsonSerializer.Serialize(activity.Last));
        await Call("tools/call", new { name = "activity_list", arguments = new { interactionId } });
        Assert.Equal("succeeded", activity.Last.Status);

        Configure("planning:read");
        tasks.Delay = true;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var blocked = http.PostAsJsonAsync(
            McpAccess.Path,
            new
            {
                jsonrpc = "2.0",
                id = 2,
                method = "tools/call",
                @params = new { name = "tasks_list" },
            },
            cancellation.Token
        );
        await tasks.Started.Task.WaitAsync(TimeSpan.FromSeconds(4));
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => blocked);
        await activity.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(4));
        Assert.Equal("cancelled", activity.Last.Status);
    }

    private sealed class Activity : IActivityService
    {
        public TaskCompletionSource Cancelled { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<ActivityDto> Entries { get; } = [];
        public ActivityDto Last => Entries[^1];

        public Task<Guid> Start(
            string action,
            string target,
            string detail,
            CancellationToken ct,
            string source = "mcp"
        )
        {
            var id = Guid.NewGuid();
            Entries.Add(
                new(id, null, source, action, "started", target, detail, "", DateTimeOffset.UnixEpoch, null)
            );
            return Task.FromResult(id);
        }

        public Task<bool> Finish(Guid id, string status, string target, string outcome, CancellationToken ct)
        {
            Assert.Equal(id, Last.Id);
            Entries[^1] = Last with { Status = status, Outcome = outcome, Target = target };
            if (status == "cancelled" && !ct.IsCancellationRequested)
            {
                Cancelled.TrySetResult();
            }
            return Task.FromResult(true);
        }

        public Task<Guid> Append(
            ActivityAppendRequestDto request,
            Guid? mcpEntryId,
            bool viaApi,
            CancellationToken ct
        )
        {
            Assert.Equal(Last.Id, mcpEntryId);
            Entries[^1] = Last with { InteractionId = request.InteractionId };
            return Task.FromResult(Last.Id);
        }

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
        ) => Task.FromResult(new ActivityPageDto(Entries.ToArray(), false, Entries.Count));
    }

    private sealed class Tasks(Activity activity) : IGoogleTasksService, ITaskPatchService
    {
        public bool Delay { get; set; }
        public TaskCompletionSource Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Creates { get; private set; }
        public ApiErrorException? CreateFailure { get; set; }
        public ApiErrorException? UpdateFailure { get; set; }
        public string? CreatedDescription { get; private set; }
        public List<(DateOnly From, DateOnly To)> Ranges { get; } = [];
        public List<(string Id, GoogleTaskCompletionRequestDto Request)> Completions { get; } = [];

        public async Task<GoogleTaskPageDto> List(CancellationToken ct)
        {
            if (Delay)
            {
                Started.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
            return new GoogleTaskPageDto(true, [], []);
        }

        public GoogleTaskQueryDto? LastFilter { get; private set; }

        public async Task<GoogleTaskQueryPageDto> Search(GoogleTaskQueryDto filter, CancellationToken ct)
        {
            LastFilter = filter;
            var page = await List(ct);
            return new(page.Connected, page.Lists, page.Tasks.Cast<object>().ToArray(), false);
        }

        public Task<GoogleTaskChangePageDto> Changes(DateTimeOffset sinceUtc, CancellationToken ct) =>
            Task.FromResult(new GoogleTaskChangePageDto(true, []));

        public Task<GoogleTaskDto> Find(string id, CancellationToken ct) =>
            id == "missing"
                ? throw new ApiErrorException("google_task_missing", 404)
                : Task.FromResult(
                    new GoogleTaskDto(
                        id,
                        "v1",
                        "sample",
                        "Full",
                        "Complete description",
                        null,
                        false,
                        false,
                        null,
                        null,
                        null,
                        null,
                        null,
                        []
                    )
                );

        public Task<GoogleTaskDto> Get(string id, string listId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<GoogleTaskOccurrencePageDto> Occurrences(DateOnly from, DateOnly to, CancellationToken ct)
        {
            Ranges.Add((from, to));
            GoogleTaskOccurrenceDto[] rows =
            [
                new("mcp/0", "Private", from, false, "Every day", null, null, true),
                new("mcp/1", "Private", from.AddDays(1), false, "Every day", null, null, true),
            ];
            return Task.FromResult(new GoogleTaskOccurrencePageDto(true, rows));
        }

        public Task<string> Create(GoogleTaskCreateRequestDto request, CancellationToken ct)
        {
            Assert.Equal("started", activity.Last.Status);
            if (CreateFailure != null)
            {
                throw CreateFailure;
            }
            Creates++;
            CreatedDescription = request.Description;
            return Task.FromResult("created");
        }

        public List<TaskPatchItemDto[]> UpdateBatches { get; } = [];
        public List<GoogleTaskBatchCreateItemDto[]> CreateBatches { get; } = [];

        // The batch fake fails every item whose etag is "stale", like Google answering 412.
        public Task<GoogleTaskBatchResultDto[]> PatchBatch(TaskPatchItemDto[] items, CancellationToken ct)
        {
            Assert.Equal("started", activity.Last.Status);
            UpdateBatches.Add(items);
            return Task.FromResult(
                items
                    .Select(
                        (item, index) =>
                            item.Task.Etag == "stale"
                                ? new GoogleTaskBatchResultDto(
                                    index,
                                    item.Id,
                                    false,
                                    null,
                                    new("ETAG_CONFLICT", "The record changed. Refresh before retrying.")
                                )
                                : new(index, item.Id, true, item.Task.Etag + "-new")
                    )
                    .ToArray()
            );
        }

        public Task<GoogleTaskBatchResultDto[]> CreateBatch(
            GoogleTaskBatchCreateItemDto[] items,
            CancellationToken ct
        )
        {
            CreateBatches.Add(items);
            return Task.FromResult(
                items
                    .Select((item, index) => new GoogleTaskBatchResultDto(index, "new-" + index, true))
                    .ToArray()
            );
        }

        public Task<string> Patch(string id, TaskPatchDto patch, CancellationToken ct) =>
            throw (System.Exception?)UpdateFailure ?? new NotSupportedException();

        public Task<GoogleTaskBatchResultDto[]> UpdateBatch(
            GoogleTaskBatchUpdateItemDto[] items,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<string> Update(string id, GoogleTaskUpdateRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<string> SetCompletion(
            string id,
            GoogleTaskCompletionRequestDto request,
            CancellationToken ct
        )
        {
            Completions.Add((id, request));
            return Task.FromResult(id);
        }

        public Task<string> CompleteDay(string id, GoogleTaskDayRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> Delete(string id, string listId, string etag, CancellationToken ct) =>
            throw new ApiErrorException("private response");
    }

    private sealed class StepClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan span) => now += span;
    }

    private sealed class Calendar : ICalendarService, IEventPatchService
    {
        public int Creates { get; private set; }

        public Task<string> Patch(string id, EventPatchDto patch, CancellationToken ct) =>
            throw new NotSupportedException();

        public List<(string Id, CalendarCompletionRequestDto Request)> Completions { get; } = [];

        public Task<CalendarPageDto> List(DateOnly from, DateOnly to, string zone, CancellationToken ct) =>
            Task.FromResult(new CalendarPageDto(true, []));

        public Task<CalendarQueryPageDto> Search(CalendarQueryDto filter, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<CalendarChangePageDto> Changes(DateTimeOffset sinceUtc, CancellationToken ct) =>
            Task.FromResult(new CalendarChangePageDto(true, []));

        public Task<CalendarEventDto> Get(string id, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<string> Create(CalendarCreateRequestDto request, CancellationToken ct)
        {
            Creates++;
            return Task.FromResult(request.Id);
        }

        public Task<string> Update(string id, CalendarUpdateRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<string> SetCompletion(
            string id,
            CalendarCompletionRequestDto request,
            CancellationToken ct
        )
        {
            Completions.Add((id, request));
            return Task.FromResult(id);
        }

        public Task<bool> Delete(string id, string etag, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
