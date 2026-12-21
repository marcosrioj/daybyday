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

public sealed class GoogleTasksTests
{
    private static readonly GoogleTaskCreateRequestDto Draft = new(
        "personal",
        "Pack a bag",
        "Water bottle",
        new DateOnly(2026, 12, 18),
        false
    );

    private sealed class Credentials(string? token) : IGoogleCalendarCredentials
    {
        public ValueTask<string?> GetAccessToken(CancellationToken ct) => ValueTask.FromResult(token);
    }

    private sealed class Transport(params Func<HttpRequestMessage, HttpResponseMessage>[] responses)
        : HttpMessageHandler,
            IHttpClientFactory
    {
        public int Calls { get; private set; }

        public PlanningChangeLog Log { get; } = new();

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Assert.Equal("https", request.RequestUri!.Scheme);
            Assert.Equal("tasks.googleapis.com", request.RequestUri.Host);
            Assert.StartsWith("/tasks/v1/", request.RequestUri.AbsolutePath);
            Assert.Equal("Bearer fixture", request.Headers.Authorization!.ToString());
            return Task.FromResult(responses[Calls++](request));
        }
    }

    private static ServiceProvider Services(Transport http, string? token = "fixture") =>
        new ServiceCollection()
            .AddTaskItemBusiness()
            .AddSingleton<IGoogleCalendarCredentials>(new Credentials(token))
            .AddSingleton<IChangeLog>(http.Log)
            .AddSingleton<IHttpClientFactory>(http)
            .BuildServiceProvider();

    private static HttpResponseMessage Reply(object body) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    [Theory]
    [InlineData("personal")]
    [InlineData("@default")]
    public async Task DetailUsesTheOriginalListAndPreservesCompletedAssignedTasks(string listId)
    {
        using var http = new Transport(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal($"/tasks/v1/lists/{listId}/tasks/task-1", request.RequestUri!.AbsolutePath);
            var fields = QueryHelpers.ParseQuery(request.RequestUri.Query)["fields"].ToString();
            Assert.Contains("assignmentInfo", fields);
            Assert.Contains("deadline/date", fields);
            return Reply(
                new
                {
                    id = "task-1",
                    etag = "v1",
                    status = "completed",
                    assignmentInfo = new { },
                    deadline = new
                    {
                        date = new
                        {
                            year = 2027,
                            month = 1,
                            day = 9,
                        },
                    },
                }
            );
        });
        await using var services = Services(http);
        var item = await services.GetRequiredService<GoogleTasksService>().Get("task-1", listId, default);
        Assert.Equal("task-1", item.Id);
        Assert.Equal(listId, item.ListId);
        Assert.True(item.ReadOnly);
        Assert.True(item.Completed);
        Assert.Equal(new DateOnly(2027, 1, 9), item.Deadline);
        Assert.Equal(1, http.Calls);
        Assert.Empty(http.Log.Entries);
    }

    [Fact]
    public async Task DetailRejectsInvalidIdsAndNeverReturnsADeletedOrDifferentTask()
    {
        using var http = new Transport(
            _ => Reply(new { id = "task-1", deleted = true }),
            _ =>
                Reply(
                    new
                    {
                        id = "task-2",
                        etag = "v1",
                        status = "needsAction",
                    }
                )
        );
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Get("mcp/1", "personal", default));
        await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Get("task-1", "../other", default));
        Assert.Equal(0, http.Calls);
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Get("task-1", "personal", default)
        );
        Assert.Equal(404, missing.Status);
        Assert.Equal("google_task_missing", missing.Message);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Get("task-1", "personal", default)
        );
        Assert.Equal("google_tasks_unavailable", error.Message);
        Assert.Equal(2, http.Calls);
    }

    [Theory]
    [InlineData(true, "completed")]
    [InlineData(false, "needsAction")]
    public async Task CompletionOnlyChangesTheSelectedOccurrenceStatus(bool completed, string status)
    {
        const string path = "/tasks/v1/lists/personal/tasks/today";
        using var http = new Transport(
            request =>
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Equal(path, request.RequestUri!.AbsolutePath);
                return Reply(
                    new
                    {
                        id = "today",
                        etag = "v1",
                        due = "2026-12-18T20:30:00Z",
                        status = completed ? "needsAction" : "completed",
                    }
                );
            },
            request =>
            {
                Assert.Equal(HttpMethod.Patch, request.Method);
                Assert.Equal(path, request.RequestUri!.AbsolutePath);
                Assert.Equal("\"v1\"", Assert.Single(request.Headers.IfMatch).Tag);
                var body = JsonSerializer.SerializeToElement(
                    Assert.IsType<JsonContent>(request.Content).Value
                );
                Assert.Single(body.EnumerateObject());
                Assert.Equal(status, body.GetProperty("status").GetString());
                return Reply(new { id = "today" });
            }
        );
        await using var services = Services(http);
        var service = services.GetRequiredService<GoogleTasksService>();
        Assert.Equal(
            "today",
            await service.SetCompletion("today", new("v1", Draft.ListId, Draft.DueDate, completed), default)
        );
        Assert.Equal(2, http.Calls);
        var entry = Assert.Single(http.Log.Entries);
        Assert.Equal("task_completion", entry.Action);
        Assert.Equal("list=personal task=today", entry.Target);
        Assert.Equal(
            new FieldChange("Status", completed ? "Open" : "Completed", completed ? "Completed" : "Open"),
            Assert.Single(entry.Changes)
        );
    }

    [Theory]
    [InlineData("today", "v1", "2026-12-19T00:00:00Z")]
    [InlineData("today", "v1", null)]
    [InlineData("tomorrow", "v1", "2026-12-18T00:00:00Z")]
    [InlineData("today", "v2", "2026-12-18T00:00:00Z")]
    public async Task CompletionRejectsAnotherDayIdOrVersionAndNeverTriesAMcpId(
        string id,
        string etag,
        string? due
    )
    {
        using var http = new Transport(_ =>
            Reply(
                new
                {
                    id,
                    etag,
                    due,
                }
            )
        );
        await using var services = Services(http);
        var service = services.GetRequiredService<GoogleTasksService>();
        var draft = new GoogleTaskCompletionRequestDto("v1", Draft.ListId, Draft.DueDate, true);
        await Assert.ThrowsAsync<ApiErrorException>(() => service.SetCompletion("mcp/today", draft, default));
        Assert.Equal(0, http.Calls);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.SetCompletion("today", draft, default)
        );
        Assert.Equal(ApiErrorException.Conflict.Message, error.Message);
        Assert.Empty(http.Log.Entries);
        Assert.Equal(1, http.Calls);
    }

    [Fact]
    public async Task OrdinaryEditAlsoSkipsUnchangedScheduleTitleAndNotesOnCompletion()
    {
        using var http = new Transport(
            _ =>
                Reply(
                    new
                    {
                        id = "today",
                        etag = "v1",
                        title = Draft.Title,
                        notes = Draft.Description,
                        status = "needsAction",
                        due = "2026-12-18T00:00:00Z",
                    }
                ),
            request =>
            {
                var body = JsonSerializer.SerializeToElement(
                    Assert.IsType<JsonContent>(request.Content).Value
                );
                Assert.Single(body.EnumerateObject());
                Assert.Equal("completed", body.GetProperty("status").GetString());
                return Reply(new { id = "today" });
            }
        );
        await using var services = Services(http);
        var service = services.GetRequiredService<GoogleTasksService>();
        Assert.Equal(
            "today",
            await service.Update(
                "today",
                new("v1", Draft.ListId, Draft.Title, Draft.Description, Draft.DueDate, true),
                default
            )
        );
    }

    [Fact]
    public async Task DisconnectedNeverFallsBackToLocalStorage()
    {
        using var http = new Transport();
        await using var services = Services(http, token: null);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        var result = await tasks.List(default);
        Assert.False(result.Connected);
        Assert.Empty(result.Lists);
        Assert.Empty(result.Tasks);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Create(Draft, default));
        Assert.Equal("google_tasks_disconnected", error.Message);
        Assert.Equal(0, http.Calls);
    }

    [Fact]
    public async Task FollowsBothPageTokensAndIncludesCompletedAndAssignedTasks()
    {
        using var http = new Transport(
            request =>
            {
                Assert.EndsWith("/users/@me/lists", request.RequestUri!.AbsolutePath);
                return Reply(
                    new
                    {
                        nextPageToken = "next list",
                        items = new[] { new { id = "a", title = "Personal" } },
                    }
                );
            },
            request =>
            {
                var query = QueryHelpers.ParseQuery(request.RequestUri!.Query);
                Assert.EndsWith("/lists/a/tasks", request.RequestUri.AbsolutePath);
                Assert.Equal("true", query["showCompleted"].ToString());
                Assert.Equal("true", query["showHidden"].ToString());
                Assert.Equal("true", query["showAssigned"].ToString());
                var fields = query["fields"].ToString();
                Assert.Contains("parent", fields);
                Assert.Contains("deadline/date", fields);
                Assert.Contains("webViewLink", fields);
                return Reply(
                    new
                    {
                        nextPageToken = "A&B",
                        items = new[]
                        {
                            new
                            {
                                id = "1",
                                etag = "v1",
                                title = "Test",
                                notes = "Detail",
                                due = "2026-12-18T00:00:00.000Z",
                                status = "completed",
                                parent = "parent1",
                                deadline = new
                                {
                                    date = new
                                    {
                                        year = 2026,
                                        month = 12,
                                        day = 20,
                                    },
                                },
                                webViewLink = "https://tasks.google.com/task/1?sa=6",
                                updated = "2026-12-18T14:00:00-08:00",
                                completed = "2026-12-18T13:00:00-08:00",
                                links = new[]
                                {
                                    new
                                    {
                                        type = "email",
                                        description = "Message",
                                        link = "https://mail.google.com/mail/fixture",
                                    },
                                    new
                                    {
                                        type = "generic",
                                        description = "Unsafe",
                                        link = "javascript:void(0)",
                                    },
                                    new
                                    {
                                        type = "generic",
                                        description = "Credentials",
                                        link = "https://user@example.org/",
                                    },
                                },
                            },
                        },
                    }
                );
            },
            request =>
            {
                Assert.Equal(
                    "A&B",
                    QueryHelpers.ParseQuery(request.RequestUri!.Query)["pageToken"].ToString()
                );
                return Reply(new { items = new[] { new { id = "2", deleted = true } } });
            },
            request =>
            {
                Assert.Equal(
                    "next list",
                    QueryHelpers.ParseQuery(request.RequestUri!.Query)["pageToken"].ToString()
                );
                return Reply(new { items = new[] { new { id = "b", title = "Shared" } } });
            },
            request =>
            {
                Assert.EndsWith("/lists/b/tasks", request.RequestUri!.AbsolutePath);
                return Reply(
                    new
                    {
                        items = new[]
                        {
                            new
                            {
                                id = "3",
                                etag = "v2",
                                title = "Assigned",
                                status = "needsAction",
                                assignmentInfo = new { },
                                deadline = new
                                {
                                    date = new
                                    {
                                        year = 0,
                                        month = 1,
                                        day = 1,
                                    },
                                },
                                webViewLink = "https://tasks.google.com.example.org/task/3",
                            },
                        },
                    }
                );
            }
        );
        await using var services = Services(http);
        var result = await services.GetRequiredService<GoogleTasksService>().List(default);
        Assert.True(result.Connected);
        Assert.Equal(["a", "b"], result.Lists.Select(x => x.Id));
        Assert.Equal(["1", "3"], result.Tasks.Select(x => x.Id));
        Assert.True(result.Tasks[0].Completed);
        Assert.Equal(Draft.DueDate, result.Tasks[0].DueDate);
        Assert.Equal("Detail", result.Tasks[0].Description);
        Assert.Equal("parent1", result.Tasks[0].ParentId);
        Assert.Equal(new DateOnly(2026, 12, 20), result.Tasks[0].Deadline);
        Assert.Equal("https://tasks.google.com/task/1", result.Tasks[0].WebLink);
        Assert.Equal(TimeSpan.Zero, result.Tasks[0].UpdatedUtc!.Value.Offset);
        Assert.Equal(22, result.Tasks[0].UpdatedUtc!.Value.Hour);
        Assert.Equal(21, result.Tasks[0].CompletedUtc!.Value.Hour);
        Assert.Equal(
            new GoogleTaskLinkDto("email", "Message", "https://mail.google.com/mail/fixture"),
            Assert.Single(result.Tasks[0].Links)
        );
        Assert.True(result.Tasks[1].ReadOnly);
        Assert.Equal("b", result.Tasks[1].ListId);
        Assert.Null(result.Tasks[1].Deadline);
        Assert.Null(result.Tasks[1].WebLink);
        Assert.Empty(result.Tasks[1].Links);
        Assert.Equal(5, http.Calls);
    }

    [Fact]
    public async Task CreatesASubtaskWithSeparateScheduledDateAndDeadline()
    {
        using var http = new Transport(request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(
                "parent:1=",
                QueryHelpers.ParseQuery(request.RequestUri!.Query)["parent"].ToString()
            );
            var body = JsonSerializer.SerializeToElement(Assert.IsType<JsonContent>(request.Content).Value);
            Assert.False(body.TryGetProperty("parent", out _));
            Assert.Equal("2026-12-18T00:00:00Z", body.GetProperty("due").GetString());
            var deadline = body.GetProperty("deadline").GetProperty("date");
            Assert.Equal(2026, deadline.GetProperty("year").GetInt32());
            Assert.Equal(12, deadline.GetProperty("month").GetInt32());
            Assert.Equal(20, deadline.GetProperty("day").GetInt32());
            return Reply(new { id = "child" });
        });
        await using var services = Services(http);
        var draft = Draft with { ParentId = "parent:1=", Deadline = new DateOnly(2026, 12, 20) };
        Assert.Equal("child", await services.GetRequiredService<GoogleTasksService>().Create(draft, default));
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, 23)]
    public async Task EditingCompletionPreservesDeadlineUnlessExplicitlySetOrCleared(bool clear, int? day)
    {
        using var http = new Transport(
            request =>
            {
                Assert.Contains("deadline/date", request.RequestUri!.Query);
                return Reply(
                    new
                    {
                        id = "a",
                        etag = "v1",
                        due = "2026-12-18T00:00:00Z",
                        title = Draft.Title,
                        notes = Draft.Description,
                        status = "needsAction",
                        deadline = new
                        {
                            date = new
                            {
                                year = 2026,
                                month = 12,
                                day = 20,
                            },
                        },
                    }
                );
            },
            request =>
            {
                Assert.Equal(HttpMethod.Patch, request.Method);
                Assert.Equal("\"v1\"", Assert.Single(request.Headers.IfMatch).Tag);
                var body = JsonSerializer.SerializeToElement(
                    Assert.IsType<JsonContent>(request.Content).Value
                );
                Assert.False(body.TryGetProperty("due", out _));
                Assert.False(body.TryGetProperty("parent", out _));
                Assert.Equal(clear || day.HasValue, body.TryGetProperty("deadline", out var deadline));
                if (clear)
                {
                    Assert.Empty(deadline.EnumerateObject());
                }
                if (day.HasValue)
                {
                    Assert.Equal(day, deadline.GetProperty("date").GetProperty("day").GetInt32());
                }
                return Reply(new { id = "a" });
            }
        );
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        DateOnly? deadline = day is int value ? new DateOnly(2026, 12, value) : null;
        var edit = new GoogleTaskUpdateRequestDto(
            "v1",
            Draft.ListId,
            Draft.Title,
            Draft.Description,
            Draft.DueDate,
            true,
            deadline,
            clear
        );
        Assert.Equal("a", await tasks.Update("a", edit, default));
        var entry = Assert.Single(http.Log.Entries);
        Assert.Equal("task_update", entry.Action);
        var expected = new List<FieldChange>();
        if (clear || day != null)
        {
            expected.Add(new("Deadline", "2026-12-20", clear ? null : "2026-12-23"));
        }
        expected.Add(new("Status", "Open", "Completed"));
        Assert.Equal(expected, entry.Changes);
    }

    [Fact]
    public async Task UsesProviderIdDateOnlyPatchAndConditionalDelete()
    {
        HttpResponseMessage Current(HttpRequestMessage request)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return Reply(
                new
                {
                    id = "a",
                    etag = "v1",
                    due = "2026-12-18T00:00:00Z",
                    title = Draft.Title,
                    notes = Draft.Description,
                    parent = "parent",
                    status = "needsAction",
                }
            );
        }
        using var http = new Transport(
            request =>
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.EndsWith("/lists/personal/tasks", request.RequestUri!.AbsolutePath);
                var body = JsonSerializer.SerializeToElement(
                    Assert.IsType<JsonContent>(request.Content).Value
                );
                Assert.False(body.TryGetProperty("id", out _));
                Assert.Equal("2026-12-18T00:00:00Z", body.GetProperty("due").GetString());
                Assert.Equal("Water bottle", body.GetProperty("notes").GetString());
                return Reply(new { id = "a" });
            },
            Current,
            request =>
            {
                Assert.Equal(HttpMethod.Patch, request.Method);
                Assert.Equal("\"v1\"", Assert.Single(request.Headers.IfMatch).Tag);
                var body = JsonSerializer.SerializeToElement(
                    Assert.IsType<JsonContent>(request.Content).Value
                );
                Assert.Equal(JsonValueKind.Null, body.GetProperty("due").ValueKind);
                Assert.Equal("completed", body.GetProperty("status").GetString());
                return Reply(new { id = "a" });
            },
            Current,
            request =>
            {
                Assert.Equal(HttpMethod.Delete, request.Method);
                Assert.Equal("\"v1\"", Assert.Single(request.Headers.IfMatch).Tag);
                return new(HttpStatusCode.NoContent);
            }
        );
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        Assert.Equal("a", await tasks.Create(Draft, default));
        Assert.Equal("a", await tasks.Update("a", new("v1", "personal", "Packed", "", null, true), default));
        Assert.True(await tasks.Delete("a", "personal", "\"v1\"", default));
        Assert.Equal(5, http.Calls);
        Assert.Equal(["task_create", "task_update", "task_delete"], http.Log.Entries.Select(e => e.Action));
        Assert.Equal("list=personal task=a", http.Log.Entries[0].Target);
        Assert.Empty(http.Log.Entries[0].Changes);
        var changes = http.Log.Entries[1].Changes;
        Assert.Contains(new FieldChange("Title", Draft.Title, "Packed"), changes);
        Assert.Contains(new FieldChange("Description", Draft.Description, null), changes);
        Assert.Contains(new FieldChange("Scheduled date", "2026-12-18", null), changes);
        var removed = http.Log.Entries[2];
        Assert.Equal("list=personal task=a", removed.Target);
        Assert.Contains(new FieldChange("Title", Draft.Title, null), removed.Changes);
        Assert.Contains(new FieldChange("Parent task", "parent", null), removed.Changes);
        Assert.All(removed.Changes, change => Assert.Null(change.After));
    }

    [Fact]
    public async Task AnUnconfirmedPatchOrDeleteDoesNotRecordAChange()
    {
        HttpResponseMessage Current(HttpRequestMessage _) =>
            Reply(
                new
                {
                    id = "a",
                    etag = "v1",
                    title = "Previous",
                }
            );
        using var http = new Transport(
            Current,
            _ => Reply(new { id = "wrong" }),
            Current,
            _ => new(HttpStatusCode.PreconditionFailed)
        );
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Update("a", new("v1", "personal", "New", "", null, false), default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Delete("a", "personal", "v1", default));
        Assert.Empty(http.Log.Entries);
    }

    [Theory]
    [InlineData("2026-12-18T16:30:00Z", 18, true, null)]
    [InlineData("2026-12-18T00:00:00Z", 18, false, null)]
    [InlineData(null, null, true, null)]
    [InlineData(null, 18, false, "2026-12-18T00:00:00Z")]
    [InlineData("2026-12-17T00:00:00Z", 18, false, "2026-12-18T00:00:00Z")]
    public async Task PatchOmitsUnchangedDueDates(
        string? currentDue,
        int? day,
        bool completed,
        string? expectedDue
    )
    {
        using var http = new Transport(
            request =>
            {
                var fields = QueryHelpers.ParseQuery(request.RequestUri!.Query)["fields"].ToString();
                Assert.Contains("due", fields.Split(','));
                return Reply(
                    new
                    {
                        id = "a",
                        etag = "v1",
                        due = currentDue,
                    }
                );
            },
            request =>
            {
                Assert.Equal(HttpMethod.Patch, request.Method);
                var body = JsonSerializer.SerializeToElement(
                    Assert.IsType<JsonContent>(request.Content).Value
                );
                Assert.Equal(expectedDue != null, body.TryGetProperty("due", out var due));
                if (expectedDue != null)
                {
                    Assert.Equal(expectedDue, due.GetString());
                }
                return Reply(new { id = "a" });
            }
        );
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        DateOnly? date = day is int value ? new DateOnly(2026, 12, value) : null;
        await tasks.Update("a", new("v1", "personal", "Revised", "", date, completed), default);
        Assert.Equal(2, http.Calls);
    }

    [Fact]
    public async Task RejectsAssignedTasksStaleWritesAndInvalidTargets()
    {
        using var http = new Transport(
            _ => Reply(new { id = "a", etag = "other" }),
            _ =>
                Reply(
                    new
                    {
                        id = "a",
                        etag = "v1",
                        assignmentInfo = new { },
                    }
                )
        );
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Create(Draft with { ListId = "../lists" }, default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Create(Draft with { Title = new string('x', 1025) }, default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Create(Draft with { ParentId = "test&parent=bad" }, default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Update("a", new("v1", "personal", "Sample", "", null, false, Draft.DueDate, true), default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Delete("a", "personal", "*", default));
        Assert.Equal(0, http.Calls);
        var stale = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Update("a", new("v1", "personal", "Sample", "", null, false), default)
        );
        Assert.Equal(409, stale.Status);
        var assigned = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Delete("a", "personal", "v1", default)
        );
        Assert.Equal("google_task_read_only", assigned.Message);
        Assert.Equal(2, http.Calls);
    }

    [Fact]
    public async Task AnAmbiguousCreateIsNeverRetried()
    {
        using var http = new Transport(_ => throw new HttpRequestException("Private diagnostic"));
        await using var services = Services(http);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            services.GetRequiredService<GoogleTasksService>().Create(Draft, default)
        );
        Assert.Equal("google_tasks_unavailable", error.Message);
        Assert.Equal(1, http.Calls);
        Assert.Empty(http.Log.Entries);
    }
}
