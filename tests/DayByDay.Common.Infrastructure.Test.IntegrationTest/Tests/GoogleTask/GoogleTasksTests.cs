using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Google;
using Microsoft.AspNetCore.WebUtilities;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;

public sealed class GoogleTasksTests
{
    private static readonly TaskCreateRequestDto Draft = new(
        "personal",
        "Pack a bag",
        "Water bottle",
        new DateOnly(2026, 12, 18),
        false
    );

    private sealed class Transport(params Func<HttpRequestMessage, HttpResponseMessage>[] responses)
        : HttpMessageHandler
    {
        public int Calls { get; private set; }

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

    private static GoogleTasks Adapter(Transport http, string? token = "fixture") =>
        new(new HttpClient(http, disposeHandler: false), new FakePlanningCredentials(token));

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
        var item = await Adapter(http).Get("task-1", listId, default);
        Assert.Equal("task-1", item.Id);
        Assert.Equal(listId, item.ListId);
        Assert.True(item.ReadOnly);
        Assert.True(item.Completed);
        Assert.Equal(new DateOnly(2027, 1, 9), item.Deadline);
        Assert.Equal(1, http.Calls);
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
        var tasks = Adapter(http);
        await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Get("a/b", "personal", default));
        await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Get("task-1", "../other", default));
        Assert.Equal(0, http.Calls);
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Get("task-1", "personal", default)
        );
        Assert.Equal(404, missing.Status);
        Assert.Equal("task_missing", missing.Message);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Get("task-1", "personal", default)
        );
        Assert.Equal("provider_unavailable", error.Message);
        Assert.Equal(2, http.Calls);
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
                return Reply(new { id = "today", etag = "v2" });
            }
        );
        var tasks = Adapter(http);
        Assert.Equal(
            "v2",
            await tasks.Update(
                "today",
                new("v1", Draft.ListId, Draft.Title, Draft.Description, Draft.DueDate, true),
                default
            )
        );
    }

    [Fact]
    public async Task DisconnectedReadsNothingAndRefusesWrites()
    {
        using var http = new Transport();
        var tasks = Adapter(http, token: null);
        Assert.Null(await tasks.List(default));
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Create(Draft, default));
        Assert.Equal("provider_disconnected", error.Message);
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
                                assignmentInfo = new
                                {
                                    linkToTask = "https://docs.google.com/document/d/sample/edit?disco=1",
                                    surfaceType = "DOCUMENT",
                                },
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
        var result = Assert.IsType<TaskPageDto>(await Adapter(http).List(default));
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
            new TaskLinkDto("email", "Message", "https://mail.google.com/mail/fixture"),
            Assert.Single(result.Tasks[0].Links)
        );
        Assert.True(result.Tasks[1].ReadOnly);
        Assert.Equal("b", result.Tasks[1].ListId);
        Assert.Null(result.Tasks[1].Deadline);
        Assert.Null(result.Tasks[1].WebLink);
        // A task assigned in Docs or Chat leads back to where it was assigned.
        Assert.Equal(
            new TaskLinkDto(
                "assignment",
                "Original task",
                "https://docs.google.com/document/d/sample/edit?disco=1"
            ),
            Assert.Single(result.Tasks[1].Links)
        );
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
        var draft = Draft with { ParentId = "parent:1=", Deadline = new DateOnly(2026, 12, 20) };
        Assert.Equal("child", await Adapter(http).Create(draft, default));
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
                return Reply(new { id = "a", etag = "v2" });
            }
        );
        var tasks = Adapter(http);
        DateOnly? deadline = day is int value ? new DateOnly(2026, 12, value) : null;
        var edit = new TaskUpdateRequestDto(
            "v1",
            Draft.ListId,
            Draft.Title,
            Draft.Description,
            Draft.DueDate,
            true,
            deadline,
            clear
        );
        Assert.Equal("v2", await tasks.Update("a", edit, default));
        Assert.Equal(2, http.Calls);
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
                return Reply(new { id = "a", etag = "v2" });
            },
            Current,
            request =>
            {
                Assert.Equal(HttpMethod.Delete, request.Method);
                Assert.Equal("\"v1\"", Assert.Single(request.Headers.IfMatch).Tag);
                return new(HttpStatusCode.NoContent);
            }
        );
        var tasks = Adapter(http);
        Assert.Equal("a", await tasks.Create(Draft, default));
        Assert.Equal("v2", await tasks.Update("a", new("v1", "personal", "Packed", "", null, true), default));
        await tasks.Delete("a", "personal", "\"v1\"", default);
        Assert.Equal(5, http.Calls);
    }

    [Fact]
    public async Task AnUnconfirmedPatchOrDeleteIsAnError()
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
        var tasks = Adapter(http);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Update("a", new("v1", "personal", "New", "", null, false), default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Delete("a", "personal", "v1", default));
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
                return Reply(new { id = "a", etag = "v2" });
            }
        );
        var tasks = Adapter(http);
        DateOnly? date = day is int value ? new DateOnly(2026, 12, value) : null;
        await tasks.Update("a", new("v1", "personal", "Revised", "", date, completed), default);
        Assert.Equal(2, http.Calls);
    }

    // Without another list Google moves the task inside its own, and without a parent to the top level.
    [Theory]
    [InlineData("work", null)]
    [InlineData("work", "parent-1")]
    [InlineData("personal", null)]
    [InlineData("personal", "parent-1")]
    public async Task MovesATaskAndAnswersItsNewEtag(string list, string? parent)
    {
        using var http = new Transport(
            request =>
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Equal("/tasks/v1/lists/personal/tasks/a", request.RequestUri!.AbsolutePath);
                return Reply(new { id = "a", etag = "v1" });
            },
            request =>
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("/tasks/v1/lists/personal/tasks/a/move", request.RequestUri!.AbsolutePath);
                var query = QueryHelpers.ParseQuery(request.RequestUri.Query);
                Assert.Equal(list == "work" ? list : null, query.GetValueOrDefault("destinationTasklist"));
                Assert.Equal(parent, query.GetValueOrDefault("parent"));
                Assert.Null(request.Content);
                return Reply(new { id = "a", etag = "v2" });
            }
        );
        var moved = await Adapter(http).Move("a", "v1", "personal", list, parent, default);
        Assert.Equal(("a", "v2"), moved);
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
        var tasks = Adapter(http);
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
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Move("a", "v1", "personal", "work/tasks", null, default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Move("a", "v1", "personal", "work", "b&fields=id", default)
        );
        Assert.Equal(0, http.Calls);
        var stale = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Move("a", "v1", "personal", "work", null, default)
        );
        Assert.Equal(409, stale.Status);
        var assigned = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Delete("a", "personal", "v1", default)
        );
        Assert.Equal("task_read_only", assigned.Message);
        Assert.Equal(2, http.Calls);
    }

    [Fact]
    public async Task AnAmbiguousCreateIsNeverRetried()
    {
        using var http = new Transport(_ => throw new HttpRequestException("Private diagnostic"));
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => Adapter(http).Create(Draft, default));
        Assert.Equal("provider_unavailable", error.Message);
        Assert.Equal(1, http.Calls);
    }
}
