using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;

public sealed class GoogleTaskDayTests
{
    private const string Link = "https://tasks.google.com/task/example";
    private const string Today = "2026-12-18T00:00:00Z";
    private const string Later = "2026-12-25T00:00:00Z";
    private static readonly GoogleTaskDayRequestDto Draft = new(
        "v1",
        "personal",
        new(2026, 12, 18),
        new(2026, 12, 25)
    );
    private static readonly Entry Original = new("current", Today, Link);
    private static readonly Entry Copy = new("next", Later, "https://tasks.google.com/task/next", "v2");

    private sealed record Entry(
        string Id,
        string Due,
        string WebViewLink,
        string Etag = "v1",
        string Title = "Check supplies",
        string Notes = "Water\nPaper",
        string Status = "needsAction",
        bool Deleted = false,
        object? AssignmentInfo = null
    );

    private sealed class Credentials(string? token) : IGoogleCalendarCredentials, IGoogleOccurrenceCredentials
    {
        public ValueTask<string?> GetAccessToken(CancellationToken ct) => ValueTask.FromResult(token);
    }

    private static ServiceProvider Services(Transport http, string? scheduleToken = "schedules") =>
        new ServiceCollection()
            .AddTaskItemBusiness()
            .AddSingleton<IGoogleCalendarCredentials>(new Credentials("tasks"))
            .AddSingleton<IGoogleOccurrenceCredentials>(new Credentials(scheduleToken))
            .AddSingleton<IChangeLog>(http.Log)
            .AddSingleton<IHttpClientFactory>(http)
            .BuildServiceProvider();

    private sealed class Transport : HttpMessageHandler, IHttpClientFactory
    {
        private const string Path = "/tasks/v1/lists/personal/tasks";
        public Entry Current { get; set; } = Original;
        public string ScheduleLink { get; init; } = Link;
        public List<Entry> Following { get; } = [];
        public object? Rule { get; init; } = new { weeklySchedule = new { daysOfWeek = new[] { "FRIDAY" } } };
        public List<string> Steps { get; } = [];
        public Entry Verification { get; init; } = Copy;
        public bool RejectCreate { get; init; }
        public bool ShowNextDate { get; init; }
        public Action? AfterVerify { get; set; }
        public Func<Task>? BeforeCreate { get; init; }

        public PlanningChangeLog Log { get; } = new();

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        private static HttpResponseMessage Reply(object body) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            var uri = request.RequestUri!;
            if (uri.Host == "tasksmcp.googleapis.com")
            {
                Assert.Equal("Bearer schedules", request.Headers.Authorization!.ToString());
                var message = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                var parameters = message.GetProperty("params");
                Assert.Equal("list_tasks", parameters.GetProperty("name").GetString());
                var window = parameters
                    .GetProperty("arguments")
                    .GetProperty("filter")
                    .GetProperty("timeFilter");
                var date = window.GetProperty("startDate").Deserialize<DateOnly>();
                Assert.Equal(date, window.GetProperty("endDate").Deserialize<DateOnly>());
                Assert.True(date == Draft.DueDate || date == Draft.NextDate);
                var row = new
                {
                    id = date == Draft.DueDate ? "schedule" : "following",
                    scheduledDate = date,
                    title = Original.Title,
                    description = Original.Notes,
                    link = ScheduleLink,
                    completed = false,
                    recurrenceRule = Rule,
                };
                return Reply(
                    new
                    {
                        jsonrpc = "2.0",
                        id = message.GetProperty("id"),
                        result = new
                        {
                            structuredContent = new
                            {
                                tasks = date == Draft.DueDate || ShowNextDate ? new[] { row } : [],
                            },
                        },
                    }
                );
            }

            Assert.Equal("tasks.googleapis.com", uri.Host);
            Assert.Equal("Bearer tasks", request.Headers.Authorization!.ToString());
            switch (request.Method.Method, uri.AbsolutePath)
            {
                case ("GET", Path):
                    // Return any existing copies on a second page.
                    if (QueryHelpers.ParseQuery(uri.Query).ContainsKey("pageToken"))
                    {
                        return Reply(new { items = Following });
                    }
                    return Reply(
                        new
                        {
                            items = new[] { Current },
                            nextPageToken = Following.Count == 0 ? null : "more",
                        }
                    );
                case ("POST", Path):
                    Steps.Add("create");
                    var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                    Assert.Equal(Original.Title, body.GetProperty("title").GetString());
                    Assert.Equal(Original.Notes, body.GetProperty("notes").GetString());
                    Assert.Equal(Later, body.GetProperty("due").GetString());
                    Assert.Equal("needsAction", body.GetProperty("status").GetString());
                    Assert.Equal(
                        ["due", "notes", "status", "title"],
                        body.EnumerateObject().Select(field => field.Name).Order(StringComparer.Ordinal)
                    );
                    if (RejectCreate)
                    {
                        return new(HttpStatusCode.ServiceUnavailable);
                    }
                    if (BeforeCreate != null)
                    {
                        await BeforeCreate();
                    }
                    Following.Add(Copy);
                    return Reply(new { id = Copy.Id });
                case ("GET", Path + "/next"):
                    Steps.Add("verify");
                    AfterVerify?.Invoke();
                    return Reply(Verification);
                case ("GET", Path + "/current"):
                    Steps.Add("recheck");
                    return Reply(Current);
                case ("PATCH", Path + "/current"):
                    Steps.Add("complete");
                    Assert.Equal($"\"{Current.Etag}\"", Assert.Single(request.Headers.IfMatch).Tag);
                    var patch = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                    Assert.Single(patch.EnumerateObject());
                    Assert.Equal("completed", patch.GetProperty("status").GetString());
                    Current = Current with { Status = "completed", Etag = "done" };
                    return Reply(new { id = Current.Id });
                default:
                    throw new InvalidOperationException("Unexpected Google request.");
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VerifiesTheCreatedOrExistingCopyBeforeCompletingOnlyTheOriginal(bool exists)
    {
        using var http = new Transport();
        if (exists)
        {
            http.Following.Add(Copy);
        }
        await using var services = Services(http);
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        Assert.Equal("current", await tasks.CompleteDay("current", Draft, default));
        Assert.Equal(Copy, Assert.Single(http.Following));
        var entry = Assert.Single(http.Log.Entries);
        Assert.Equal("task_complete_day", entry.Action);
        Assert.Equal("list=personal task=current", entry.Target);
        Assert.Equal(new FieldChange("Status", "Open", "Completed"), Assert.Single(entry.Changes));
        Assert.Equal(
            exists ? new[] { "verify", "recheck", "complete" } : ["create", "verify", "recheck", "complete"],
            http.Steps
        );
    }

    [Theory]
    [InlineData("?sa=6", "?authuser=0")]
    [InlineData("", "?sa=6&authuser=sample%40example.invalid")]
    public async Task MatchesOneTaskAcrossGoogleNavigationParameters(string taskQuery, string scheduleQuery)
    {
        using var http = new Transport
        {
            Current = Original with { WebViewLink = Link + taskQuery },
            ScheduleLink = Link + scheduleQuery,
        };
        await using var services = Services(http);
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        Assert.Equal("current", await tasks.CompleteDay("current", Draft, default));
        Assert.Equal(["create", "verify", "recheck", "complete"], http.Steps);
    }

    [Theory]
    [InlineData("https://tasks.google.com/task/Example?authuser=0")]
    [InlineData("https://tasks.google.com.example.org/task/example?authuser=0")]
    [InlineData("https://tasks.google.com/task/example/other?sa=6")]
    [InlineData("https://tasks.google.com/task/example?sa=6&other=1")]
    [InlineData("https://tasks.google.com/task/example?sa=6#other")]
    public async Task NeverMatchesAnUnrelatedTaskLink(string link)
    {
        using var http = new Transport { ScheduleLink = link };
        await using var services = Services(http);
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.CompleteDay("current", Draft, default)
        );
        Assert.Equal("google_task_repeat_changed", error.Message);
        Assert.Empty(http.Steps);
    }

    [Fact]
    public async Task DuplicateTaskLinksOnTheSameDateBlockDayCompletionEvenWhenTheirQueriesDiffer()
    {
        using var http = new Transport();
        http.Following.Add(Original with { Id = "other", WebViewLink = Link + "?sa=6" });
        await using var services = Services(http);
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.CompleteDay("current", Draft, default)
        );
        Assert.Equal("google_task_repeat_changed", error.Message);
        Assert.Empty(http.Steps);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequiresGoogleEvidenceBeforeAdvancingACountLimitedRule(bool visible)
    {
        using var http = new Transport
        {
            Rule = new
            {
                dailySchedule = new { },
                interval = 7,
                countLimit = 2,
            },
            ShowNextDate = visible,
        };
        await using var services = Services(http);
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        if (visible)
        {
            await tasks.CompleteDay("current", Draft, default);
            Assert.Equal(["create", "verify", "recheck", "complete"], http.Steps);
        }
        else
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
                tasks.CompleteDay("current", Draft, default)
            );
            Assert.Equal("google_task_repeat_changed", error.Message);
            Assert.Empty(http.Steps);
        }
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("changed")]
    [InlineData("completed")]
    public async Task AmbiguousOrConflictingNextTasksStopBothWrites(string conflict)
    {
        using var http = new Transport();
        if (conflict == "duplicate")
        {
            http.Following.Add(Copy with { Id = "another", WebViewLink = Link + "-another" });
        }
        http.Following.Add(
            conflict switch
            {
                "changed" => Copy with { Notes = "Different reminder" },
                "completed" => Copy with { Status = "completed" },
                _ => Copy,
            }
        );
        await using var services = Services(http);
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.CompleteDay("current", Draft, default)
        );
        Assert.Equal("google_task_next_conflict", error.Message);
        Assert.Empty(http.Steps);
    }

    [Theory]
    [InlineData("etag")]
    [InlineData("due")]
    [InlineData("link")]
    [InlineData("assigned")]
    [InlineData("completed")]
    [InlineData("missing rule")]
    [InlineData("wrong next date")]
    [InlineData("disconnected")]
    public async Task RequiresTheCurrentEditableTaskAndItsFreshGoogleSchedule(string change)
    {
        using var http = new Transport
        {
            Current = change switch
            {
                "etag" => Original with { Etag = "stale" },
                "due" => Original with { Due = Later },
                "link" => Original with { WebViewLink = Link + "-other" },
                "assigned" => Original with { AssignmentInfo = new { } },
                "completed" => Original with { Status = "completed" },
                _ => Original,
            },
            Rule = change == "missing rule" ? null : new { dailySchedule = new { }, interval = 7 },
        };
        await using var services = Services(http, change == "disconnected" ? null : "schedules");
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        var request =
            change == "wrong next date" ? Draft with { NextDate = Draft.DueDate.AddDays(1) } : Draft;
        await Assert.ThrowsAsync<ApiErrorException>(() => tasks.CompleteDay("current", request, default));
        Assert.Empty(http.Steps);
    }

    [Fact]
    public async Task InvalidIdentifiersAndDatesCannotRequestACopy()
    {
        using var http = new Transport();
        await using var services = Services(http);
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        await Assert.ThrowsAsync<ApiErrorException>(() => tasks.CompleteDay("mcp/current", Draft, default));
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.CompleteDay("current", Draft with { NextDate = Draft.DueDate }, default)
        );
        Assert.Empty(http.Steps);
    }

    [Theory]
    [InlineData("create failure")]
    [InlineData("id")]
    [InlineData("title")]
    [InlineData("notes")]
    [InlineData("due")]
    [InlineData("completed")]
    [InlineData("assigned")]
    [InlineData("deleted")]
    public async Task AFailedOrUnverifiedCreationLeavesTheOriginalOpen(string change)
    {
        using var http = new Transport
        {
            RejectCreate = change == "create failure",
            Verification = change switch
            {
                "id" => Copy with { Id = "unexpected" },
                "title" => Copy with { Title = "Other" },
                "notes" => Copy with { Notes = "" },
                "due" => Copy with { Due = Today },
                "completed" => Copy with { Status = "completed" },
                "assigned" => Copy with { AssignmentInfo = new { } },
                "deleted" => Copy with { Deleted = true },
                _ => Copy,
            },
        };
        await using var services = Services(http);
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.CompleteDay("current", Draft, default)
        );
        Assert.Equal("google_task_next_unconfirmed", error.Message);
        Assert.Empty(http.Log.Entries);
        Assert.Equal(http.RejectCreate ? new[] { "create" } : ["create", "verify"], http.Steps);
        Assert.Equal(Original, http.Current);
    }

    [Fact]
    public async Task AStaleOriginalAfterVerificationAllowsRetryWithoutAnotherCopy()
    {
        using var http = new Transport();
        http.AfterVerify = () => http.Current = Original with { Etag = "v3" };
        await using var services = Services(http);
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.CompleteDay("current", Draft, default)
        );
        Assert.Equal("google_task_day_unconfirmed", error.Message);
        Assert.Empty(http.Log.Entries);
        Assert.Equal(["create", "verify", "recheck"], http.Steps);
        http.AfterVerify = null;
        await tasks.CompleteDay("current", Draft with { Etag = http.Current.Etag }, default);
        Assert.Single(http.Following);
        Assert.Equal(["create", "verify", "recheck", "verify", "recheck", "complete"], http.Steps);
    }

    [Fact]
    public async Task CancellationDuringVerificationStopsBeforeCompletion()
    {
        using var cts = new CancellationTokenSource();
        using var http = new Transport { AfterVerify = cts.Cancel };
        await using var services = Services(http);
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            tasks.CompleteDay("current", Draft, cts.Token)
        );
        Assert.Equal(["create", "verify"], http.Steps);
        Assert.Equal(Original, http.Current);
    }

    [Fact]
    public async Task OverlappingRequestsCannotCreateTwoCopies()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var http = new Transport
        {
            BeforeCreate = () =>
            {
                entered.TrySetResult();
                return resume.Task;
            },
        };
        await using var services = Services(http);
        using var secondScope = services.CreateScope();
        var first = services.GetRequiredService<IGoogleTasksService>().CompleteDay("current", Draft, default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = secondScope
            .ServiceProvider.GetRequiredService<IGoogleTasksService>()
            .CompleteDay("current", Draft, default);
        resume.SetResult();
        await first;
        await Assert.ThrowsAsync<ApiErrorException>(() => second);
        Assert.Single(http.Following);
        Assert.Equal(["create", "verify", "recheck", "complete"], http.Steps);
    }
}
