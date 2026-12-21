using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Planning.Business.TaskItem.Service;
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
        "\"v1\"",
        "personal",
        new(2026, 12, 18),
        new(2026, 12, 25)
    );
    private static readonly Entry Original = new("current", Today, Link);
    private static readonly Entry Completed = Original with { Status = "completed", Etag = "\"done\"" };
    private static readonly Entry Copy = new("copy", Later, "https://tasks.google.com/task/copy", "\"v2\"");
    private static readonly Occurrence Scheduled = new(
        "schedule",
        Draft.DueDate,
        Link,
        new { weeklySchedule = new { daysOfWeek = new[] { "FRIDAY" } } }
    );
    private static readonly Occurrence Next = Scheduled with
    {
        Id = "following",
        ScheduledDate = Draft.NextDate,
        Link = "https://tasks.google.com/task/next?authuser=0",
    };

    private sealed record Occurrence(
        string Id,
        DateOnly ScheduledDate,
        string Link,
        object? RecurrenceRule,
        string? TaskListId = "schedule-list",
        string Title = "Check supplies",
        string Description = "Water\nPaper",
        string ScheduledTime = "13:00:00",
        string TimeZone = "America/Vancouver",
        bool Completed = false
    );

    private sealed record Entry(
        string Id,
        string Due,
        string WebViewLink,
        string Etag = "\"v1\"",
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

    private static HttpResponseMessage Reply(object body) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    private sealed class Transport : HttpMessageHandler, IHttpClientFactory
    {
        private const string Path = "/tasks/v1/lists/personal/tasks";
        public Entry Current { get; set; } = Original;
        public Occurrence Schedule { get; init; } = Scheduled;
        public Occurrence[] NextDates { get; init; } = [Next];
        public DateOnly ExpectedNextDate { get; init; } = Draft.NextDate;
        public List<Entry> Following { get; } = [];
        public List<string> Steps { get; } = [];
        public Action? AfterVerify { get; set; }
        public Func<Task>? BeforePatch { get; init; }
        public Func<HttpResponseMessage>? PatchReply { get; init; }
        public Func<HttpResponseMessage>? Readback { get; init; }

        public PlanningChangeLog Log { get; } = new();

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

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
                Assert.True(date == Draft.DueDate || date == ExpectedNextDate);
                if (date == ExpectedNextDate)
                {
                    Steps.Add("verify");
                    AfterVerify?.Invoke();
                }
                return Reply(
                    new
                    {
                        jsonrpc = "2.0",
                        id = message.GetProperty("id"),
                        result = new
                        {
                            structuredContent = new
                            {
                                tasks = date == Draft.DueDate ? new[] { Schedule } : NextDates,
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
                case ("GET", Path + "/current"):
                    if (Steps.Contains("complete"))
                    {
                        Steps.Add("readback");
                        return Readback?.Invoke() ?? Reply(Current);
                    }
                    Steps.Add("recheck");
                    return Reply(Current);
                case ("PATCH", Path + "/current"):
                    Steps.Add("complete");
                    Assert.Equal("id,status,due", QueryHelpers.ParseQuery(uri.Query)["fields"].ToString());
                    Assert.Equal(Current.Etag, Assert.Single(request.Headers.IfMatch).Tag);
                    var patch = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                    Assert.Single(patch.EnumerateObject());
                    Assert.Equal("completed", patch.GetProperty("status").GetString());
                    if (BeforePatch != null)
                    {
                        await BeforePatch();
                    }
                    if (PatchReply != null)
                    {
                        return PatchReply();
                    }
                    Current = Current with { Status = "completed", Etag = Completed.Etag };
                    return Reply(
                        new
                        {
                            Current.Id,
                            Current.Status,
                            Current.Due,
                        }
                    );
                default:
                    throw new InvalidOperationException("Unexpected Google request.");
            }
        }
    }

    private static void AssertCompletionLogged(Transport http)
    {
        var entry = Assert.Single(http.Log.Entries);
        Assert.Equal("task_complete_day", entry.Action);
        Assert.Equal("list=personal task=current", entry.Target);
        Assert.Equal(new FieldChange("Status", "Open", "Completed"), Assert.Single(entry.Changes));
    }

    private static async Task AssertFailure(Transport http, string code, int status, params string[] steps)
    {
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.CompleteDay("current", Draft, default)
        );
        Assert.Equal(code, error.Message);
        Assert.Equal(status, error.Status);
        Assert.Equal(steps, http.Steps);
        Assert.Empty(http.Log.Entries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VerifiesTheNativeNextDateAndCompletesOnlyTheOriginal(bool hasCopy)
    {
        var standalone = Next with { Id = "standalone", Link = Copy.WebViewLink, RecurrenceRule = null };
        using var http = new Transport { NextDates = hasCopy ? [standalone, Next] : [Next] };
        if (hasCopy)
        {
            http.Following.Add(Copy);
        }
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        Assert.Equal("current", await tasks.CompleteDay("current", Draft, default));
        Assert.Equal(["verify", "recheck", "complete"], http.Steps);
        AssertCompletionLogged(http);
    }

    [Theory]
    [InlineData("?sa=6", "?authuser=0")]
    [InlineData("", "?sa=6&authuser=sample%40example.invalid")]
    public async Task MatchesOneTaskAcrossGoogleNavigationParameters(string taskQuery, string scheduleQuery)
    {
        using var http = new Transport
        {
            Current = Original with { WebViewLink = Link + taskQuery },
            Schedule = Scheduled with { Link = Link + scheduleQuery },
        };
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        Assert.Equal("current", await tasks.CompleteDay("current", Draft, default));
        Assert.Equal(["verify", "recheck", "complete"], http.Steps);
    }

    [Theory]
    [InlineData("https://tasks.google.com/task/Example?authuser=0")]
    [InlineData("https://tasks.google.com.example.org/task/example?authuser=0")]
    [InlineData("https://tasks.google.com/task/example/other?sa=6")]
    [InlineData("https://tasks.google.com/task/example?sa=6&other=1")]
    [InlineData("https://tasks.google.com/task/example?sa=6#other")]
    public async Task NeverMatchesAnUnrelatedTaskLink(string link)
    {
        using var http = new Transport { Schedule = Scheduled with { Link = link } };
        await AssertFailure(http, "google_task_repeat_changed", 409);
    }

    [Fact]
    public async Task DuplicateTaskLinksOnTheSameDateBlockDayCompletionEvenWhenTheirQueriesDiffer()
    {
        using var http = new Transport();
        http.Following.Add(Original with { Id = "other", WebViewLink = Link + "?sa=6" });
        await AssertFailure(http, "google_task_repeat_changed", 409);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequiresTheNextOccurrenceEvenWithASharedLinkAndCountLimit(bool visible)
    {
        var rule = new
        {
            dailySchedule = new { },
            interval = 7,
            countLimit = 2,
        };
        using var http = new Transport
        {
            Schedule = Scheduled with { RecurrenceRule = rule, TaskListId = null },
            NextDates = visible ? [Next with { RecurrenceRule = rule, Link = Link, TaskListId = null }] : [],
        };
        if (!visible)
        {
            await AssertFailure(http, "google_task_next_unconfirmed", 502, "verify");
            return;
        }
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        Assert.Equal("current", await tasks.CompleteDay("current", Draft, default));
        Assert.Equal(["verify", "recheck", "complete"], http.Steps);
    }

    [Fact]
    public async Task AnExplicitDefaultIntervalAndReorderedWeekdaysDescribeTheSameRepeat()
    {
        var monday = Draft.DueDate.AddDays(3);
        var rule = new { weeklySchedule = new { daysOfWeek = new[] { "MONDAY", "FRIDAY" } } };
        var reordered = new
        {
            weeklySchedule = new { daysOfWeek = new[] { "FRIDAY", "MONDAY" } },
            interval = 1,
        };
        using var http = new Transport
        {
            Schedule = Scheduled with { RecurrenceRule = rule },
            ExpectedNextDate = monday,
            NextDates = [Next with { RecurrenceRule = reordered, ScheduledDate = monday }],
        };
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        var request = Draft with { NextDate = monday };
        Assert.Equal("current", await tasks.CompleteDay("current", request, default));
        Assert.Equal(["verify", "recheck", "complete"], http.Steps);
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("standalone")]
    [InlineData("other list")]
    [InlineData("unknown list")]
    [InlineData("other date")]
    public async Task NeverSubstitutesACopyForAnUnverifiedNextOccurrence(string change)
    {
        using var http = new Transport
        {
            NextDates = change switch
            {
                "standalone" => [Next with { Link = Copy.WebViewLink, RecurrenceRule = null }],
                "other list" => [Next with { TaskListId = "other" }],
                "unknown list" => [Next with { TaskListId = null }],
                "other date" => [Next with { ScheduledDate = Draft.DueDate }],
                _ => [],
            },
        };
        http.Following.Add(Copy);
        await AssertFailure(http, "google_task_next_unconfirmed", 502, "verify");
        Assert.Equal(Original, http.Current);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("duplicate id")]
    [InlineData("description")]
    [InlineData("time")]
    [InlineData("zone")]
    [InlineData("rule")]
    [InlineData("list")]
    [InlineData("completed")]
    public async Task AmbiguousOrConflictingNextOccurrencesBlockCompletion(string conflict)
    {
        using var http = new Transport
        {
            NextDates = conflict switch
            {
                "duplicate id" => [Next, Next],
                "description" => [Next with { Description = "Different reminder" }],
                "time" => [Next with { ScheduledTime = "14:00:00" }],
                "zone" => [Next with { TimeZone = "America/Toronto" }],
                "rule" => [Next with { RecurrenceRule = new { dailySchedule = new { } } }],
                "list" => [Next with { Link = Link, TaskListId = "other" }],
                "completed" => [Next with { Completed = true }],
                _ => [Next, Next with { Id = "another", Link = Link + "-another" }],
            },
        };
        await AssertFailure(http, "google_task_next_conflict", 409, "verify");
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
            Schedule = change == "missing rule" ? Scheduled with { RecurrenceRule = null } : Scheduled,
        };
        await using var services = Services(http, change == "disconnected" ? null : "schedules");
        var tasks = services.GetRequiredService<GoogleTasksService>();
        var request =
            change == "wrong next date" ? Draft with { NextDate = Draft.DueDate.AddDays(1) } : Draft;
        await Assert.ThrowsAsync<ApiErrorException>(() => tasks.CompleteDay("current", request, default));
        Assert.Empty(http.Steps);
    }

    [Fact]
    public async Task InvalidIdentifiersAndDatesCannotCompleteAnOccurrence()
    {
        using var http = new Transport();
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        await Assert.ThrowsAsync<ApiErrorException>(() => tasks.CompleteDay("mcp/current", Draft, default));
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.CompleteDay("current", Draft with { NextDate = Draft.DueDate }, default)
        );
        Assert.Empty(http.Steps);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "google_task_day_rejected", 422)]
    [InlineData(HttpStatusCode.UnprocessableEntity, "google_task_day_rejected", 422)]
    [InlineData(HttpStatusCode.PreconditionFailed, "revision_conflict", 409)]
    [InlineData(HttpStatusCode.Conflict, "revision_conflict", 409)]
    [InlineData(HttpStatusCode.Unauthorized, "google_reconnect", 503)]
    [InlineData(HttpStatusCode.Forbidden, "google_tasks_denied", 422)]
    [InlineData(HttpStatusCode.NotFound, "google_task_missing", 404)]
    [InlineData(HttpStatusCode.TooManyRequests, "google_tasks_busy", 503)]
    public async Task KnownPatchFailuresPreserveTheReasonWithoutRetryOrReadback(
        HttpStatusCode response,
        string code,
        int status
    )
    {
        using var http = new Transport { PatchReply = () => new(response) };
        await AssertFailure(http, code, status, "verify", "recheck", "complete");
    }

    [Theory]
    [InlineData("gateway")]
    [InlineData("lost")]
    [InlineData("timeout")]
    [InlineData("invalid")]
    [InlineData("incomplete")]
    [InlineData("id")]
    [InlineData("status")]
    [InlineData("due")]
    public async Task AnUncertainPatchIsConfirmedOnceByReadingTheCompletedOriginal(string failure)
    {
        using var http = new Transport
        {
            PatchReply = () =>
                failure switch
                {
                    "gateway" => new(HttpStatusCode.BadGateway),
                    "lost" => throw new HttpRequestException(),
                    "timeout" => throw new TaskCanceledException(),
                    "invalid" => new(HttpStatusCode.OK) { Content = new StringContent("{") },
                    "incomplete" => Reply(new { Completed.Id }),
                    "id" => Reply(Completed with { Id = "other" }),
                    "status" => Reply(Original),
                    "due" => Reply(Completed with { Due = Later }),
                    _ => throw new InvalidOperationException(),
                },
            Readback = () => Reply(Completed with { WebViewLink = Link + "?sa=6" }),
        };
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        Assert.Equal("current", await tasks.CompleteDay("current", Draft, default));
        Assert.Equal(["verify", "recheck", "complete", "readback"], http.Steps);
        AssertCompletionLogged(http);
    }

    [Fact]
    public async Task AnOpenOriginalAfterALostResponseIsReportedWithoutRetry()
    {
        using var http = new Transport { PatchReply = () => throw new HttpRequestException() };
        await AssertFailure(http, "google_task_day_open", 409, "verify", "recheck", "complete", "readback");
    }

    [Theory]
    [InlineData("unavailable")]
    [InlineData("deleted")]
    [InlineData("id")]
    [InlineData("date")]
    [InlineData("title")]
    [InlineData("link")]
    [InlineData("status")]
    [InlineData("invalid etag")]
    [InlineData("unchanged etag")]
    public async Task AnUnverifiableOriginalAfterALostResponseRemainsUnconfirmed(string failure)
    {
        using var http = new Transport
        {
            PatchReply = () => throw new HttpRequestException(),
            Readback = () =>
                failure switch
                {
                    "unavailable" => new(HttpStatusCode.ServiceUnavailable),
                    "deleted" => Reply(Completed with { Deleted = true }),
                    "id" => Reply(Completed with { Id = "other" }),
                    "date" => Reply(Completed with { Due = Later }),
                    "title" => Reply(Completed with { Title = "Other" }),
                    "link" => Reply(Completed with { WebViewLink = Link + "-other" }),
                    "status" => Reply(Completed with { Status = "unknown" }),
                    "invalid etag" => Reply(Completed with { Etag = "*" }),
                    "unchanged etag" => Reply(Completed with { Etag = Original.Etag }),
                    _ => throw new InvalidOperationException(),
                },
        };
        await AssertFailure(
            http,
            "google_task_day_unconfirmed",
            502,
            "verify",
            "recheck",
            "complete",
            "readback"
        );
    }

    [Theory]
    [InlineData("etag")]
    [InlineData("date")]
    [InlineData("title")]
    [InlineData("link")]
    [InlineData("completed")]
    public async Task AStaleOriginalAfterScheduleVerificationDoesNotSendAPatch(string change)
    {
        using var http = new Transport();
        var stale = change switch
        {
            "etag" => Original with { Etag = "\"v3\"" },
            "title" => Original with { Title = "Other" },
            "link" => Original with { WebViewLink = Link + "-other" },
            "completed" => Original with { Status = "completed" },
            _ => Original with { Due = Later },
        };
        http.AfterVerify = () => http.Current = stale;
        await AssertFailure(http, "revision_conflict", 409, "verify", "recheck");
    }

    [Fact]
    public async Task CancellationDuringVerificationStopsBeforeCompletion()
    {
        using var cts = new CancellationTokenSource();
        using var http = new Transport { AfterVerify = cts.Cancel };
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            tasks.CompleteDay("current", Draft, cts.Token)
        );
        Assert.Equal(["verify"], http.Steps);
        Assert.Equal(Original, http.Current);
        Assert.Empty(http.Log.Entries);
    }

    [Fact]
    public async Task CallerCancellationDuringPatchDoesNotStartReadbackOrRetry()
    {
        using var cts = new CancellationTokenSource();
        using var http = new Transport
        {
            PatchReply = () =>
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            },
        };
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            tasks.CompleteDay("current", Draft, cts.Token)
        );
        Assert.Equal(["verify", "recheck", "complete"], http.Steps);
        Assert.Empty(http.Log.Entries);
    }

    [Fact]
    public async Task OverlappingRequestsCanOnlyCompleteTheSelectedDayOnce()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var http = new Transport
        {
            BeforePatch = () =>
            {
                entered.TrySetResult();
                return resume.Task;
            },
        };
        await using var services = Services(http);
        using var secondScope = services.CreateScope();
        var first = services.GetRequiredService<GoogleTasksService>().CompleteDay("current", Draft, default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = secondScope
            .ServiceProvider.GetRequiredService<GoogleTasksService>()
            .CompleteDay("current", Draft, default);
        resume.SetResult();
        Assert.Equal("current", await first);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => second);
        Assert.Equal("revision_conflict", error.Message);
        Assert.Equal(["verify", "recheck", "complete"], http.Steps);
        AssertCompletionLogged(http);
    }
}
