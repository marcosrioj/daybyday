using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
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
            .AddSingleton<IHttpClientFactory>(http)
            .BuildServiceProvider();

    private static HttpResponseMessage Reply(object body) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    [Fact]
    public async Task DisconnectedNeverFallsBackToLocalStorage()
    {
        using var http = new Transport();
        await using var services = Services(http, token: null);
        var tasks = services.GetRequiredService<IGoogleTasksService>();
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
                            },
                        },
                    }
                );
            }
        );
        await using var services = Services(http);
        var result = await services.GetRequiredService<IGoogleTasksService>().List(default);
        Assert.True(result.Connected);
        Assert.Equal(["a", "b"], result.Lists.Select(x => x.Id));
        Assert.Equal(["1", "3"], result.Tasks.Select(x => x.Id));
        Assert.True(result.Tasks[0].Completed);
        Assert.Equal(Draft.DueDate, result.Tasks[0].DueDate);
        Assert.Equal("Detail", result.Tasks[0].Description);
        Assert.True(result.Tasks[1].ReadOnly);
        Assert.Equal("b", result.Tasks[1].ListId);
        Assert.Equal(5, http.Calls);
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
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        Assert.Equal("a", await tasks.Create(Draft, default));
        Assert.Equal("a", await tasks.Update("a", new("v1", "personal", "Packed", "", null, true), default));
        Assert.True(await tasks.Delete("a", "personal", "\"v1\"", default));
        Assert.Equal(5, http.Calls);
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
        var tasks = services.GetRequiredService<IGoogleTasksService>();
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
        var tasks = services.GetRequiredService<IGoogleTasksService>();
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Create(Draft with { ListId = "../lists" }, default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            tasks.Create(Draft with { Title = new string('x', 1025) }, default)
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
            services.GetRequiredService<IGoogleTasksService>().Create(Draft, default)
        );
        Assert.Equal("google_tasks_unavailable", error.Message);
        Assert.Equal(1, http.Calls);
    }
}
